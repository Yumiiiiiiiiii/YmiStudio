using NUnit.Framework;
using UnityEngine;

namespace Ymi.PhotoStudio.Tests
{
    public class PreviewMathTests
    {
        static readonly Vector2 Box = new Vector2(400, 300);
        static readonly Vector2 Image = new Vector2(2048, 2560);

        [TestCase(1f)] [TestCase(1.5f)] [TestCase(2f)]
        public void FitShowsTheWholeImageWithoutStretching(float ppp)
        {
            var r = PreviewMath.ImageRect(Box, Image, PreviewMath.FitZoom(Box, Image, ppp), Vector2.zero, ppp);
            Assert.AreEqual(300, r.height, 0.01f);
            Assert.AreEqual(Image.x / Image.y, r.width / r.height, 0.0001f);
            Assert.AreEqual(200, r.center.x, 0.01f);
        }

        [Test]
        public void FillCoversTheBoxAndActualMapsOnePixelToOnePixel()
        {
            var fill = PreviewMath.ImageRect(Box, Image, PreviewMath.FillZoom(Box, Image, 1), Vector2.zero, 1);
            Assert.GreaterOrEqual(fill.width, Box.x - 0.01f);
            Assert.GreaterOrEqual(fill.height, Box.y - 0.01f);
            var actual = PreviewMath.ImageRect(Box, Image, 1, Vector2.zero, 2);
            Assert.AreEqual(1024, actual.width, 0.01f);
        }

        [Test]
        public void ZoomKeepsThePixelUnderTheCursor()
        {
            var cursor = new Vector2(260, 110);
            var before = PreviewMath.ImageRect(Box, Image, 0.4f, Vector2.zero, 1);
            var pan = PreviewMath.ZoomAt(Box, cursor, Vector2.zero, 0.4f, 0.8f);
            var after = PreviewMath.ImageRect(Box, Image, 0.8f, pan, 1);
            var a = Vector2.Scale(cursor - before.position, new Vector2(1 / before.width, 1 / before.height));
            var b = Vector2.Scale(cursor - after.position, new Vector2(1 / after.width, 1 / after.height));
            Assert.AreEqual(a.x, b.x, 0.001f);
            Assert.AreEqual(a.y, b.y, 0.001f);
        }

        [Test]
        public void PanCannotLoseTheImage()
        {
            var r = PreviewMath.ImageRect(Box, Image, 1, new Vector2(1e6f, -1e6f), 1);
            Assert.AreEqual(0, r.x, 0.01f);
            Assert.AreEqual(Box.y, r.yMax, 0.01f);
        }

        [Test]
        public void FocusCentresTheArea()
        {
            var area = new Rect(0.4f, 0.1f, 0.2f, 0.2f);
            PreviewMath.Focus(Box, Image, area, 1, out var zoom, out var pan);
            var r = PreviewMath.ImageRect(Box, Image, zoom, pan, 1);
            Assert.AreEqual(Box.x / 2, r.x + area.center.x * r.width, 0.5f);
            Assert.AreEqual(Box.y / 2, r.y + area.center.y * r.height, 0.5f);
            Assert.LessOrEqual(area.height * r.height, Box.y + 0.5f);
        }

        [Test]
        public void LayoutDoesNotFlickerAroundABoundary()
        {
            Assert.AreEqual(LayoutClass.Medium, PreviewMath.Classify(995, LayoutClass.Medium));
            Assert.AreEqual(LayoutClass.Compact, PreviewMath.Classify(980, LayoutClass.Medium));
            Assert.AreEqual(LayoutClass.Compact, PreviewMath.Classify(1005, LayoutClass.Compact));
            Assert.AreEqual(LayoutClass.Medium, PreviewMath.Classify(1020, LayoutClass.Compact));
            Assert.AreEqual(LayoutClass.Small, PreviewMath.Classify(480, LayoutClass.Large));
            Assert.AreEqual(LayoutClass.Large, PreviewMath.Classify(1920, LayoutClass.Small));
        }
    }
}
