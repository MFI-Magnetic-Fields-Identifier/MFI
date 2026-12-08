from dataclasses import dataclass
from math import isfinite
from pathlib import Path
from typing import Any

from PIL import Image


DEFAULT_PROMPTS = (
    "industrial electric motor",
    "electric induction motor",
    "DC electric motor",
    "stepper motor",
    "electric motor with metal housing",
)


class ObjectDetectorUnavailableError(RuntimeError):
    """YOLO-World não está instalado ou não conseguiu carregar os pesos."""


@dataclass(frozen=True)
class MotorDetection:
    label: str
    confidence: float
    # Coordenadas normalizadas em relação à imagem original: 0.0 a 1.0.
    x: float
    y: float
    width: float
    height: float


class MotorObjectDetector:
    """Localiza motores usando YOLO-World com vocabulário de texto configurável.

    Este detector é open-vocabulary e não foi treinado especificamente no dataset
    do MFI. Confiança e prompts devem ser validados com imagens independentes do
    ambiente real antes de qualquer utilização operacional.
    """

    def __init__(
        self,
        model_path: str | Path = "yolov8s-worldv2.pt",
        *,
        prompts: tuple[str, ...] = DEFAULT_PROMPTS,
        confidence: float = 0.25,
        image_size: int = 640,
        max_detections: int = 20,
        iou_threshold: float = 0.60,
    ) -> None:
        if not prompts or any(not prompt.strip() for prompt in prompts):
            raise ValueError("Informe ao menos um prompt não vazio para o detector.")
        if not 0.0 < confidence < 1.0:
            raise ValueError("A confiança do detector deve estar entre 0 e 1.")
        if image_size < 320 or max_detections < 1 or not 0.0 < iou_threshold <= 1.0:
            raise ValueError("Tamanho de imagem ou limite de detecções inválido.")
        try:
            from ultralytics import YOLOWorld

            self.model = YOLOWorld(str(model_path))
            self.model.set_classes(list(prompts))
        except Exception as error:
            raise ObjectDetectorUnavailableError(
                f"Não foi possível carregar YOLO-World ({model_path}): {error}"
            ) from error
        self.prompts = prompts
        self.confidence = confidence
        self.image_size = image_size
        self.max_detections = max_detections
        self.iou_threshold = iou_threshold

    def detect(self, photo: Image.Image) -> list[MotorDetection]:
        try:
            result_list = self.model.predict(
                source=photo.convert("RGB"),
                imgsz=self.image_size,
                conf=self.confidence,
                max_det=self.max_detections,
                verbose=False,
            )
        except Exception as error:
            raise ObjectDetectorUnavailableError(f"Falha durante a detecção YOLO-World: {error}") from error

        if not result_list:
            return []
        result: Any = result_list[0]
        boxes = getattr(result, "boxes", None)
        if boxes is None or len(boxes) == 0:
            return []

        xyxy = boxes.xyxy.detach().cpu().tolist()
        scores = boxes.conf.detach().cpu().tolist()
        class_indices = boxes.cls.detach().cpu().tolist()
        image_width, image_height = photo.size
        detections: list[MotorDetection] = []
        names = getattr(result, "names", {})

        for coordinates, score, class_index in zip(xyxy, scores, class_indices, strict=True):
            left, top, right, bottom = (float(value) for value in coordinates)
            confidence = float(score)
            if not isfinite(confidence) or not all(isfinite(value) for value in (left, top, right, bottom)):
                continue
            left = min(max(left, 0.0), float(image_width))
            right = min(max(right, 0.0), float(image_width))
            top = min(max(top, 0.0), float(image_height))
            bottom = min(max(bottom, 0.0), float(image_height))
            if right <= left or bottom <= top:
                continue
            label = names.get(int(class_index), "electric motor") if isinstance(names, dict) else "electric motor"
            detections.append(MotorDetection(
                label=str(label),
                confidence=max(0.0, min(confidence, 1.0)),
                x=left / image_width,
                y=top / image_height,
                width=(right - left) / image_width,
                height=(bottom - top) / image_height,
            ))

        # Supressão adicional entre rótulos de texto: o mesmo motor pode receber
        # caixas sobrepostas de prompts diferentes no detector open-vocabulary.
        ranked = sorted(detections, key=lambda item: item.confidence, reverse=True)
        selected: list[MotorDetection] = []
        for candidate in ranked:
            candidate_left = candidate.x
            candidate_top = candidate.y
            candidate_right = candidate.x + candidate.width
            candidate_bottom = candidate.y + candidate.height
            duplicate = False
            for previous in selected:
                previous_left = previous.x
                previous_top = previous.y
                previous_right = previous.x + previous.width
                previous_bottom = previous.y + previous.height
                intersection_width = max(0.0, min(candidate_right, previous_right) - max(candidate_left, previous_left))
                intersection_height = max(0.0, min(candidate_bottom, previous_bottom) - max(candidate_top, previous_top))
                intersection = intersection_width * intersection_height
                union = candidate.width * candidate.height + previous.width * previous.height - intersection
                iou = intersection / union if union > 0 else 0.0
                if iou >= self.iou_threshold:
                    duplicate = True
                    break
            if not duplicate:
                selected.append(candidate)
            if len(selected) >= self.max_detections:
                break
        return selected
