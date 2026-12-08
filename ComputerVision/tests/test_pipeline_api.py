import pytest
from PIL import Image

pytest.importorskip("fastapi")
pytest.importorskip("torch")
pytest.importorskip("torchvision")

from mfi_cv.pipeline_api import _run_pipeline
from mfi_cv.data.object_detector import MotorDetection
from mfi_cv.data.presence_classifier import PresencePrediction


class PresenceMotor:
    def __init__(self, label: str, confidence: float = 0.96) -> None:
        self.label = label
        self.confidence = confidence

    def predict_photo(self, _photo: Image.Image) -> PresencePrediction:
        return PresencePrediction(self.label, self.confidence)


class Detector:
    def __init__(self, detections: list[MotorDetection]) -> None:
        self.detections = detections
        self.called = False

    def detect(self, _photo: Image.Image) -> list[MotorDetection]:
        self.called = True
        return self.detections


class TypeClassifier:
    def __init__(self, status: str = "accepted") -> None:
        self.status = status
        self.received_sizes: list[tuple[int, int]] = []

    def predict_photo(self, photo: Image.Image, *, top_k: int = 3):
        self.received_sizes.append(photo.size)
        assert top_k == 3
        return {
            "candidates": [{"model_id": "motor_inducao", "score": 0.93}],
            "status": self.status,
        }


def test_negative_presence_stops_pipeline_before_yolo_or_type_classifier() -> None:
    detector = Detector([])
    types = TypeClassifier()

    response = _run_pipeline(Image.new("RGB", (640, 480)), PresenceMotor("non_motor"), detector, types)

    assert response.presence == "non_motor"
    assert response.pipeline_status == "non_motor"
    assert response.detections == []
    assert detector.called is False
    assert types.received_sizes == []


def test_positive_presence_detects_box_and_classifies_the_cropped_region() -> None:
    detector = Detector([MotorDetection(
        label="industrial electric motor", confidence=0.88,
        x=0.25, y=0.2, width=0.5, height=0.6,
    )])
    types = TypeClassifier()

    response = _run_pipeline(Image.new("RGB", (640, 480)), PresenceMotor("motor"), detector, types)

    assert response.presence == "motor"
    assert response.pipeline_status == "identified"
    assert len(response.detections) == 1
    assert response.detections[0].bounding_box.model_dump() == {
        "x": 0.25, "y": 0.2, "width": 0.5, "height": 0.6,
    }
    assert response.detections[0].candidates[0].model_id == "motor_inducao"
    assert types.received_sizes == [(344, 310)]


def test_uncertain_presence_uses_yolo_as_second_signal_but_requires_confirmation() -> None:
    detector = Detector([MotorDetection(
        label="industrial electric motor", confidence=0.91,
        x=0.1, y=0.1, width=0.6, height=0.7,
    )])
    types = TypeClassifier(status="accepted")

    response = _run_pipeline(Image.new("RGB", (400, 300)), PresenceMotor("uncertain", 0.58), detector, types)

    assert detector.called is True
    assert response.presence == "uncertain"
    assert response.pipeline_status == "needs_confirmation"
    assert len(response.detections) == 1
    assert response.message and "Confirme visualmente" in response.message



def test_identify_http_endpoint_returns_normalized_coordinates(monkeypatch) -> None:
    import asyncio
    from io import BytesIO

    from fastapi import FastAPI

    httpx = pytest.importorskip("httpx")
    from mfi_cv import pipeline_api

    detector = Detector([MotorDetection(
        label="industrial electric motor", confidence=0.89,
        x=0.2, y=0.1, width=0.4, height=0.6,
    )])
    presence = PresenceMotor("motor", 0.94)
    types = TypeClassifier("accepted")
    monkeypatch.setattr(pipeline_api, "_load_components", lambda _request: (presence, detector, types))

    app = FastAPI()
    app.include_router(pipeline_api.router)
    image = BytesIO()
    Image.new("RGB", (320, 240), "gray").save(image, format="JPEG")

    async def check() -> None:
        async with httpx.AsyncClient(
            transport=httpx.ASGITransport(app=app), base_url="http://test",
        ) as client:
            response = await client.post(
                "/identify", content=image.getvalue(), headers={"Content-Type": "image/jpeg"},
            )
        assert response.status_code == 200, response.text
        payload = response.json()
        assert payload["presence"] == "motor"
        assert payload["pipeline_status"] == "identified"
        assert payload["detections"][0]["bounding_box"] == {
            "x": 0.2, "y": 0.1, "width": 0.4, "height": 0.6,
        }

    asyncio.run(check())

def test_detector_miss_is_not_reported_as_non_motor() -> None:
    detector = Detector([])
    response = _run_pipeline(
        Image.new("RGB", (100, 80)), PresenceMotor("motor"), detector, TypeClassifier(),
    )

    assert response.presence == "motor"
    assert response.pipeline_status == "motor_not_located"
    assert response.detections == []


def test_yolo_world_deduplicates_overlapping_prompts(monkeypatch) -> None:
    import sys
    from types import ModuleType, SimpleNamespace

    from mfi_cv.data.object_detector import MotorObjectDetector

    class Vector:
        def __init__(self, values):
            self.values = values
        def detach(self):
            return self
        def cpu(self):
            return self
        def tolist(self):
            return self.values

    class Boxes:
        xyxy = Vector([[100, 100, 400, 400], [110, 110, 410, 410], [600, 600, 900, 900]])
        conf = Vector([0.93, 0.84, 0.77])
        cls = Vector([0, 1, 2])
        def __len__(self):
            return 3

    class FakeYOLOWorld:
        def __init__(self, _model_path):
            self.prompts = []
        def set_classes(self, prompts):
            self.prompts = prompts
        def predict(self, **_kwargs):
            return [SimpleNamespace(boxes=Boxes(), names={0: "industrial motor", 1: "induction motor", 2: "DC motor"})]

    fake_module = ModuleType("ultralytics")
    fake_module.YOLOWorld = FakeYOLOWorld
    monkeypatch.setitem(sys.modules, "ultralytics", fake_module)

    detector = MotorObjectDetector("test-weights.pt", prompts=("motor", "induction motor", "DC motor"))
    detections = detector.detect(Image.new("RGB", (1000, 1000)))

    assert len(detections) == 2
    assert detections[0].label == "industrial motor"
    assert detections[0].confidence == 0.93
    assert detections[0].x == 0.1
    assert detections[1].label == "DC motor"
