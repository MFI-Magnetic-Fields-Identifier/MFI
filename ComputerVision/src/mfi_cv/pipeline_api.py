from __future__ import annotations

from io import BytesIO
from logging import getLogger
from os import getenv
from pathlib import Path
from threading import RLock
from typing import Literal

from fastapi import APIRouter, HTTPException, Request
from PIL import ImageOps
from pydantic import BaseModel, Field
from starlette.concurrency import run_in_threadpool
from starlette.requests import ClientDisconnect

from .data.motor_classifier import ModelUnavailableError, MotorClassifier
from .data.object_detector import MotorObjectDetector, ObjectDetectorUnavailableError
from .data.photo_files import PhotoSizeError, open_photo
from .data.presence_classifier import (
    MotorPresenceClassifier,
    PresenceClassifierUnavailableError,
)

router = APIRouter(tags=["identification-pipeline"])
logger = getLogger(__name__)
MAX_UPLOAD_BYTES = 8 * 1024 * 1024
MAX_IMAGE_PIXELS = 24_000_000
IMAGE_MEDIA_TYPES = {"image/jpeg": "JPEG", "image/png": "PNG", "image/webp": "WEBP"}

PipelineStatus = Literal[
    "motor", "non_motor", "uncertain", "motor_not_located", "identified", "needs_confirmation",
]


class BoundingBoxResponse(BaseModel):
    x: float = Field(ge=0, le=1)
    y: float = Field(ge=0, le=1)
    width: float = Field(gt=0, le=1)
    height: float = Field(gt=0, le=1)


class CandidateResponse(BaseModel):
    model_id: str
    score: float = Field(ge=0, le=1)


class DetectionResponse(BaseModel):
    label: str
    detector_confidence: float = Field(ge=0, le=1)
    bounding_box: BoundingBoxResponse
    candidates: list[CandidateResponse]
    classification_status: Literal["accepted", "needs_confirmation", "unknown"]


class IdentificationResponse(BaseModel):
    presence: Literal["motor", "non_motor", "uncertain"]
    presence_confidence: float = Field(ge=0, le=1)
    pipeline_status: PipelineStatus
    detections: list[DetectionResponse]
    message: str | None = None


class PipelineHealthResponse(BaseModel):
    status: Literal["ok", "unavailable"]
    presence_checkpoint_configured: bool
    type_checkpoint_available: bool
    detector_configured: bool
    detector_package_installed: bool


def _type_checkpoint() -> Path | None:
    configured = getenv("MFI_CHECKPOINT")
    if configured:
        path = Path(configured)
        return path if path.is_file() else None
    relative = Path("models") / "web-motor-types-v2" / "best.pt"
    candidates = (Path.cwd() / relative, Path(__file__).resolve().parents[2] / relative)
    return next((path for path in candidates if path.is_file()), None)


def _load_components(request: Request):
    state = request.app.state
    lock = getattr(state, "mfi_pipeline_lock", None)
    if lock is None:
        lock = RLock()
        state.mfi_pipeline_lock = lock
    with lock:
        cached = getattr(state, "mfi_pipeline_components", None)
        if cached is not None:
            return cached

        presence_path = getenv("MFI_PRESENCE_CHECKPOINT")
        if not presence_path:
            raise HTTPException(
                503,
                "Classificador de presença não configurado. Defina MFI_PRESENCE_CHECKPOINT para o checkpoint treinado.",
            )
        motor_types = getattr(state, "classifier", None)
        type_path = _type_checkpoint()
        if motor_types is None and type_path is None:
            raise HTTPException(
                503,
                "Checkpoint de tipos indisponível. Defina MFI_CHECKPOINT ou inclua o modelo web-motor-types-v2.",
            )
        if getattr(motor_types, "is_demo", False):
            raise HTTPException(503, "O pipeline não aceita checkpoint de demonstração sintética para tipos de motores.")
        detector_path = getenv("MFI_YOLO_WORLD_MODEL", "yolov8s-worldv2.pt")
        prompts_value = getenv(
            "MFI_YOLO_PROMPTS",
            "industrial electric motor,electric induction motor,DC electric motor,stepper motor,electric motor with metal housing",
        )
        prompts = tuple(value.strip() for value in prompts_value.split(",") if value.strip())
        try:
            presence = MotorPresenceClassifier(
                presence_path,
                motor_threshold=float(getenv("MFI_PRESENCE_THRESHOLD", "0.75")),
                non_motor_threshold=float(getenv("MFI_NON_MOTOR_THRESHOLD", "0.90")),
            )
            detector = MotorObjectDetector(
                detector_path,
                prompts=prompts,
                confidence=float(getenv("MFI_YOLO_CONFIDENCE", "0.25")),
                image_size=int(getenv("MFI_YOLO_IMAGE_SIZE", "640")),
                iou_threshold=float(getenv("MFI_YOLO_IOU", "0.60")),
            )
            if motor_types is None:
                motor_types = MotorClassifier(type_path)
            if getattr(motor_types, "is_demo", False):
                raise ValueError("O pipeline não aceita checkpoint de demonstração sintética para tipos de motores.")
        except (PresenceClassifierUnavailableError, ObjectDetectorUnavailableError,
                ModelUnavailableError, ValueError) as error:
            logger.exception("Não foi possível inicializar o pipeline de identificação")
            raise HTTPException(503, f"Pipeline de identificação indisponível: {error}") from error
        cached = (presence, detector, motor_types)
        state.mfi_pipeline_components = cached
        return cached


def _run_pipeline(photo, presence_classifier, detector, type_classifier) -> IdentificationResponse:
    presence = presence_classifier.predict_photo(photo)
    if presence.label == "non_motor":
        return IdentificationResponse(
            presence="non_motor",
            presence_confidence=presence.confidence,
            pipeline_status="non_motor",
            detections=[],
            message="A imagem não foi reconhecida como um motor elétrico. Nenhum tipo de motor foi atribuído.",
        )
    # A classe não motor confirmada encerra o fluxo. Na zona incerta, o YOLO
    # funciona como uma segunda evidência independente: pode localizar um motor,
    # mas a presença continua marcada como incerta e exige confirmação humana.
    located = detector.detect(photo)
    if not located:
        uncertain = presence.label == "uncertain"
        return IdentificationResponse(
            presence="uncertain" if uncertain else "motor",
            presence_confidence=presence.confidence,
            pipeline_status="uncertain" if uncertain else "motor_not_located",
            detections=[],
            message=(
                "A presença do motor continua incerta e o detector não encontrou uma região confiável. "
                "Tente outra foto com melhor enquadramento."
                if uncertain else
                "A imagem parece conter um motor, mas o detector não conseguiu localizar uma região confiável. Nenhuma simulação foi posicionada."
            ),
        )

    detections: list[DetectionResponse] = []
    width, height = photo.size
    for item in located:
        left = max(0, int(item.x * width))
        top = max(0, int(item.y * height))
        right = min(width, int((item.x + item.width) * width + 0.999))
        bottom = min(height, int((item.y + item.height) * height + 0.999))
        # O pequeno contexto ao redor da caixa ajuda o classificador sem perder a localização.
        margin_x = max(1, int((right - left) * 0.04))
        margin_y = max(1, int((bottom - top) * 0.04))
        crop = photo.crop((
            max(0, left - margin_x),
            max(0, top - margin_y),
            min(width, right + margin_x),
            min(height, bottom + margin_y),
        ))
        prediction = type_classifier.predict_photo(crop, top_k=3)
        detections.append(DetectionResponse(
            label=item.label,
            detector_confidence=item.confidence,
            bounding_box=BoundingBoxResponse(
                x=item.x, y=item.y, width=item.width, height=item.height,
            ),
            candidates=[CandidateResponse(**candidate) for candidate in prediction["candidates"]],
            classification_status=prediction["status"],
        ))

    any_accepted = any(item.classification_status == "accepted" for item in detections)
    if presence.label == "uncertain":
        pipeline_status = "needs_confirmation"
        message = (
            "YOLO localizou uma região candidata, mas a verificação de presença não foi conclusiva. "
            "Confirme visualmente que a região contém um motor antes de considerar o tipo sugerido."
        )
    elif any_accepted:
        pipeline_status = "identified"
        message = (
            "Motor localizado e tipo classificado. As linhas eletromagnéticas exibidas são uma "
            "simulação analítica/conceitual, não uma medição da câmera."
        )
    else:
        pipeline_status = "needs_confirmation"
        message = "Motor localizado. Confira o tipo sugerido antes de usar os dados técnicos."
    return IdentificationResponse(
        presence="uncertain" if presence.label == "uncertain" else "motor",
        presence_confidence=presence.confidence,
        pipeline_status=pipeline_status,
        detections=detections,
        message=message,
    )


async def _read_image_request(request: Request) -> tuple[BytesIO, str]:
    media_type = request.headers.get("content-type", "").partition(";")[0].strip().lower()
    expected = IMAGE_MEDIA_TYPES.get(media_type)
    if expected is None:
        raise HTTPException(415, "Use image/jpeg, image/png ou image/webp.")
    content_length = request.headers.get("content-length")
    if content_length:
        try:
            length = int(content_length)
        except ValueError as error:
            raise HTTPException(400, "Content-Length inválido.") from error
        if length < 0:
            raise HTTPException(400, "Content-Length inválido.")
        if length > MAX_UPLOAD_BYTES:
            raise HTTPException(413, "A foto excede o limite de 8 MiB.")
    data = BytesIO()
    try:
        async for chunk in request.stream():
            if data.tell() + len(chunk) > MAX_UPLOAD_BYTES:
                raise HTTPException(413, "A foto excede o limite de 8 MiB.")
            data.write(chunk)
    except ClientDisconnect as error:
        raise HTTPException(400, "Envio interrompido.") from error
    if not data.tell():
        raise HTTPException(400, "O corpo deve conter uma fotografia.")
    data.seek(0)
    return data, expected


@router.get("/pipeline/health", response_model=PipelineHealthResponse)
def pipeline_health(request: Request) -> PipelineHealthResponse:
    try:
        from importlib.util import find_spec

        detector_installed = find_spec("ultralytics") is not None
    except (ImportError, ValueError):
        detector_installed = False
    presence_configured = bool(getenv("MFI_PRESENCE_CHECKPOINT"))
    type_model = getattr(request.app.state, "classifier", None)
    type_available = (_type_checkpoint() is not None or type_model is not None) and not getattr(type_model, "is_demo", False)
    try:
        _load_components(request)
        detector_loaded = True
    except HTTPException:
        detector_loaded = False
    return PipelineHealthResponse(
        status="ok" if presence_configured and type_available and detector_installed and detector_loaded else "unavailable",
        presence_checkpoint_configured=presence_configured,
        type_checkpoint_available=type_available,
        detector_configured=detector_loaded,
        detector_package_installed=detector_installed,
    )

@router.post("/identify", response_model=IdentificationResponse)
async def identify(request: Request) -> IdentificationResponse:
    presence, detector, motor_types = _load_components(request)
    file, expected_format = await _read_image_request(request)
    try:
        with open_photo(file, max_pixels=MAX_IMAGE_PIXELS) as photo:
            if photo.format != expected_format:
                raise HTTPException(415, "O conteúdo da foto difere do Content-Type.")
            oriented_photo = ImageOps.exif_transpose(photo).convert("RGB")
            return await run_in_threadpool(_run_pipeline, oriented_photo, presence, detector, motor_types)
    except HTTPException:
        raise
    except PhotoSizeError as error:
        raise HTTPException(413, "A foto excede o limite de 24 megapixels.") from error
    except (OSError, ValueError) as error:
        raise HTTPException(400, "Fotografia inválida.") from error
    except (ObjectDetectorUnavailableError, ModelUnavailableError) as error:
        logger.exception("Falha durante o pipeline de identificação")
        raise HTTPException(503, "Falha em um dos modelos de identificação.") from error
    finally:
        file.close()
