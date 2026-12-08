from dataclasses import dataclass
from pathlib import Path

from PIL import Image

from .motor_classifier import ModelUnavailableError, MotorClassifier


class PresenceClassifierUnavailableError(RuntimeError):
    """O classificador binário não está instalado ou não é compatível."""


@dataclass(frozen=True)
class PresencePrediction:
    label: str
    confidence: float


class MotorPresenceClassifier:
    """Primeira etapa: distingue motor visível, não motor e incerteza.

    O checkpoint deve ser treinado com as classes `motor` e `non_motor` usando
    o treinador MobileNetV3 Small do MFI. A rejeição negativa usa um limiar
    separado e mais conservador para reduzir a chance de descartar motores em
    fotos de ambientes industriais.
    """

    def __init__(
        self,
        checkpoint: str | Path,
        *,
        motor_threshold: float = 0.75,
        non_motor_threshold: float = 0.90,
    ) -> None:
        if not 0.5 < motor_threshold <= 1.0:
            raise ValueError("O limiar para aceitar motor deve estar entre 0,5 e 1,0.")
        if not 0.5 < non_motor_threshold <= 1.0:
            raise ValueError("O limiar para rejeitar não motor deve estar entre 0,5 e 1,0.")
        try:
            classifier = MotorClassifier(checkpoint)
            if classifier.is_demo:
                raise ValueError("Checkpoints sintéticos não podem ser usados em produção.")
            if set(classifier.class_ids) != {"motor", "non_motor"}:
                raise ValueError(
                    "O checkpoint de presença precisa conter exatamente as classes `motor` e `non_motor`."
                )
        except (ModelUnavailableError, ValueError) as error:
            raise PresenceClassifierUnavailableError(str(error)) from error
        self.classifier = classifier
        self.motor_threshold = motor_threshold
        self.non_motor_threshold = non_motor_threshold

    def predict_photo(self, photo: Image.Image) -> PresencePrediction:
        prediction = self.classifier.predict_photo(photo, top_k=2)
        candidate = prediction["candidates"][0]
        if candidate["model_id"] == "motor":
            if candidate["score"] >= self.motor_threshold:
                return PresencePrediction("motor", candidate["score"])
        elif candidate["score"] >= self.non_motor_threshold:
            return PresencePrediction("non_motor", candidate["score"])
        return PresencePrediction("uncertain", candidate["score"])
