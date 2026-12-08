"""Pipeline de identificação em duas etapas: presença → tipo.

Fluxo:
1. MotorPresenceClassifier decide se há motor, não motor ou incerteza.
2. Se presença == "motor" ou "uncertain": MotorObjectDetector localiza caixas.
3. Para cada caixa detectada: MotorClassifier classifica o recorte.
4. A resposta unifica presença, caixas e candidatos de tipo.
"""

from __future__ import annotations

from io import BytesIO
from logging import getLogger
from typing import TYPE_CHECKING, Literal

from fastapi import APIRouter, HTTPException, Request
from pydantic import BaseModel
from starlette.concurrency import run_in_threadpool

from .data.motor_classifier import ModelUnavailableError
from .data.photo_files import PhotoSizeError, open_photo

if TYPE_CHECKING:
    from PIL import Image

    from .data.motor_classifier import MotorClassifier
    from .data.object_detector import MotorObjectDetector
    from .data.presence_classifier import MotorPresenceClassifier

logger = getLogger(__name__)

MAX_UPLOAD_BYTES = 8 * 1024 * 1024
MAX_IMAGE_PIXELS = 24_000_000
IMAGE_MEDIA_TYPES = {"image/jpeg": "JPEG", "image/png": "PNG", "image/webp": "WEBP"}

# Margem de recorte aplicada em volta da caixa detectada antes de classificar o tipo.
# O valor é relativo ao tamanho da caixa (não da imagem).
_CROP_PADDING = 0.0375

PresenceLabel = Literal["motor", "non_motor", "uncertain"]
PipelineStatus = Literal["identified", "needs_confirmation", "non_motor", "motor_not_located", "unavailable"]


class BoundingBox(BaseModel):
    x: float
    y: float
    width: float
    height: float


class TypeCandidate(BaseModel):
    model_id: str
    score: float


class DetectionResult(BaseModel):
    label: str
    confidence: float
    bounding_box: BoundingBox
    candidates: list[TypeCandidate]
    type_status: str


class PipelineResponse(BaseModel):
    presence: PresenceLabel
    presence_confidence: float
    pipeline_status: PipelineStatus
    detections: list[DetectionResult]
    message: str | None = None


def _crop_with_padding(photo: "Image.Image", detection: "object") -> "Image.Image":
    """Recorta a região da detecção com margem, em coordenadas normalizadas."""
    w, h = photo.size
    pad_x = detection.width * _CROP_PADDING  # type: ignore[attr-defined]
    pad_y = detection.height * _CROP_PADDING  # type: ignore[attr-defined]
    left = max(0.0, detection.x - pad_x)  # type: ignore[attr-defined]
    top = max(0.0, detection.y - pad_y)  # type: ignore[attr-defined]
    right = min(1.0, detection.x + detection.width + pad_x)  # type: ignore[attr-defined]
    bottom = min(1.0, detection.y + detection.height + pad_y)  # type: ignore[attr-defined]
    px_left = round(left * w)
    px_top = round(top * h)
    px_right = round(right * w)
    px_bottom = round(bottom * h)
    if px_right <= px_left or px_bottom <= px_top:
        return photo
    return photo.crop((px_left, px_top, px_right, px_bottom))


def _run_pipeline(
    photo: "Image.Image",
    presence_classifier: "MotorPresenceClassifier",
    detector: "MotorObjectDetector",
    type_classifier: "MotorClassifier",
) -> PipelineResponse:
    """Executa o pipeline completo de identificação numa imagem já aberta.

    Separada da camada HTTP para ser testável de forma síncrona.
    """
    presence = presence_classifier.predict_photo(photo)

    if presence.label == "non_motor":
        return PipelineResponse(
            presence="non_motor",
            presence_confidence=presence.confidence,
            pipeline_status="non_motor",
            detections=[],
            message="Nenhum motor elétrico identificado na imagem.",
        )

    # Para "motor" ou "uncertain" tenta localizar com o detector.
    detections_raw = detector.detect(photo)

    if not detections_raw:
        if presence.label == "motor":
            # O classificador de presença reconheceu o motor mas o detector não localizou.
            return PipelineResponse(
                presence="motor",
                presence_confidence=presence.confidence,
                pipeline_status="motor_not_located",
                detections=[],
                message="Motor reconhecido mas não foi possível localizá-lo na imagem.",
            )
        # uncertain + sem detecção
        return PipelineResponse(
            presence="uncertain",
            presence_confidence=presence.confidence,
            pipeline_status="needs_confirmation",
            detections=[],
            message="Confirme visualmente se há um motor na imagem.",
        )

    detection_results: list[DetectionResult] = []
    for det in detections_raw:
        crop = _crop_with_padding(photo, det)
        type_prediction = type_classifier.predict_photo(crop, top_k=3)
        detection_results.append(DetectionResult(
            label=det.label,
            confidence=det.confidence,
            bounding_box=BoundingBox(x=det.x, y=det.y, width=det.width, height=det.height),
            candidates=[TypeCandidate(model_id=c["model_id"], score=c["score"]) for c in type_prediction["candidates"]],
            type_status=type_prediction["status"],
        ))

    if presence.label == "uncertain":
        return PipelineResponse(
            presence="uncertain",
            presence_confidence=presence.confidence,
            pipeline_status="needs_confirmation",
            detections=detection_results,
            message="Confirme visualmente se o objeto detectado é um motor.",
        )

    return PipelineResponse(
        presence="motor",
        presence_confidence=presence.confidence,
        pipeline_status="identified",
        detections=detection_results,
    )


# ---------------------------------------------------------------------------
# Router FastAPI
# ---------------------------------------------------------------------------

router = APIRouter()


def _load_components(request: Request) -> "tuple[MotorPresenceClassifier, MotorObjectDetector, MotorClassifier]":
    presence = request.app.state.presence_classifier
    detector = request.app.state.detector
    classifier = request.app.state.classifier
    if presence is None or classifier is None:
        raise HTTPException(503, "Pipeline de identificação indisponível.")
    if detector is None:
        raise HTTPException(503, "Detector de localização indisponível.")
    return presence, detector, classifier


def _do_pipeline(
    file: "BytesIO",
    expected_format: str,
    presence: "MotorPresenceClassifier",
    detector: "MotorObjectDetector",
    classifier: "MotorClassifier",
) -> PipelineResponse:
    try:
        with open_photo(file, max_pixels=MAX_IMAGE_PIXELS) as photo:
            if photo.format != expected_format:
                raise HTTPException(415, "O conteúdo da foto difere do Content-Type.")
            return _run_pipeline(photo, presence, detector, classifier)
    except PhotoSizeError as error:
        raise HTTPException(413, "A foto excede o limite de 24 megapixels.") from error
    except (OSError, ValueError) as error:
        raise HTTPException(400, "Fotografia inválida.") from error
    except ModelUnavailableError as error:
        logger.warning("Falha no pipeline: %s", error)
        raise HTTPException(503, "Pipeline indisponível.") from error


@router.post(
    "/identify",
    response_model=PipelineResponse,
    description=(
        "Envia uma foto e executa o pipeline completo: "
        "presença → localização → classificação de tipo. "
        "Limites de 8 MiB e 24 megapixels."
    ),
    openapi_extra={
        "requestBody": {
            "required": True,
            "content": {
                media_type: {"schema": {"type": "string", "format": "binary"}}
                for media_type in IMAGE_MEDIA_TYPES
            },
        }
    },
)
async def identify(request: Request) -> PipelineResponse:
    from starlette.requests import ClientDisconnect

    presence, detector, classifier = _load_components(request)
    media_type = request.headers.get("content-type", "").partition(";")[0].strip().lower()
    expected_format = IMAGE_MEDIA_TYPES.get(media_type)
    if expected_format is None:
        raise HTTPException(415, "Use image/jpeg, image/png ou image/webp.")

    file = BytesIO()
    content_length = request.headers.get("content-length")
    if content_length is not None:
        try:
            length = int(content_length)
        except ValueError as error:
            raise HTTPException(400, "Content-Length inválido.") from error
        if length < 0:
            raise HTTPException(400, "Content-Length inválido.")
        if length > MAX_UPLOAD_BYTES:
            raise HTTPException(413, "A foto excede o limite de 8 MiB.")
    try:
        async for chunk in request.stream():
            if file.tell() + len(chunk) > MAX_UPLOAD_BYTES:
                raise HTTPException(413, "A foto excede o limite de 8 MiB.")
            file.write(chunk)
    except ClientDisconnect as error:
        raise HTTPException(400, "Envio interrompido.") from error
    if not file.tell():
        raise HTTPException(400, "O corpo deve conter uma fotografia.")
    file.seek(0)

    return await run_in_threadpool(
        _do_pipeline, file, expected_format, presence, detector, classifier
    )
