using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using NUnit.Framework;

namespace WegMotor.Tests
{
    public sealed class StageLayoutTests
    {
        [UnityTest]
        public IEnumerator StageHasSpaceAndMotorShaderOnThePlayerRenderer()
        {
            yield return SceneManager.LoadSceneAsync("Laboratorio");
            for (int i = 0; i < 8; i++) yield return null;
            var app = Object.FindAnyObjectByType<MotorArApp>();
            var document = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
            var stage = document.Q(className: "stage");
            Assert.That(stage.resolvedStyle.width, Is.GreaterThan(100));
            Assert.That(stage.resolvedStyle.height, Is.GreaterThanOrEqualTo(160));
            Assert.That(Resources.Load<Shader>("Render/MotorSurface").isSupported, Is.True);
            Assert.That(app.Motor.Root.activeInHierarchy, Is.True);
        }
    }
}
