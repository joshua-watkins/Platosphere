using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Platosphere.ViewModel;

namespace Platosphere.Application.Tests
{
    [TestClass]
    public class ImageFormatTests
    {
        [TestMethod]
        public void TheMapPickerOffersEveryFormatWindowsDecodes()
        {
            IReadOnlyList<string> extensions = ProjectionPicker.ImageFileExtensions();

            // The codecs every Windows 10 and 11 installation has, DDS included.
            foreach (string expected in new[] { ".png", ".jpg", ".jpeg", ".tif", ".tiff", ".bmp", ".gif", ".dds" })
                CollectionAssert.Contains(extensions.ToList(), expected);

            // In the form the file dialog's filter needs, each once.
            Assert.IsTrue(extensions.All(e => e.StartsWith('.') && e == e.ToLowerInvariant()));
            Assert.HasCount(extensions.Distinct(StringComparer.Ordinal).Count(), extensions);
        }
    }
}
