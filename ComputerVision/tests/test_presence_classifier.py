import pytest
from PIL import Image

pytest.importorskip("torch")
pytest.importorskip("torchvision")

from mfi_cv.data import presence_classifier


class FakeMotorClassifier:
    is_demo = False
    class_ids = ("motor", "non_motor")

    def __init__(self, _checkpoint):
        self.candidate = {"model_id": "motor", "score": 0.96}

    def predict_photo(self, _photo, *, top_k=2):
        assert top_k == 2
        return {"candidates": [self.candidate, {"model_id": "non_motor", "score": 1 - self.candidate["score"]}], "status": "accepted"}


def test_presence_uses_separate_positive_and_negative_thresholds(monkeypatch) -> None:
    monkeypatch.setattr(presence_classifier, "MotorClassifier", FakeMotorClassifier)
    classifier = presence_classifier.MotorPresenceClassifier("unused.pt")
    photo = Image.new("RGB", (32, 24))

    assert classifier.predict_photo(photo).label == "motor"

    classifier.classifier.candidate = {"model_id": "non_motor", "score": 0.85}
    assert classifier.predict_photo(photo).label == "uncertain"

    classifier.classifier.candidate = {"model_id": "non_motor", "score": 0.95}
    assert classifier.predict_photo(photo).label == "non_motor"

    classifier.classifier.candidate = {"model_id": "motor", "score": 0.70}
    assert classifier.predict_photo(photo).label == "uncertain"


def test_presence_rejects_demo_checkpoints(monkeypatch) -> None:
    class DemoClassifier(FakeMotorClassifier):
        is_demo = True

    monkeypatch.setattr(presence_classifier, "MotorClassifier", DemoClassifier)
    with pytest.raises(presence_classifier.PresenceClassifierUnavailableError, match="sintéticos"):
        presence_classifier.MotorPresenceClassifier("unused.pt")
