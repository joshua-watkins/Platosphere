using System;
using System.Linq;
using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlateCarree.Model.World;

namespace PlateCarree.Tests
{
    [TestClass]
    public class PlatonicSolidsTests
    {
        [TestMethod]
        [DataRow(Geometry.Tetrahedron, 4, 4, 3)]
        [DataRow(Geometry.Cube, 8, 6, 4)]
        [DataRow(Geometry.Octahedron, 6, 8, 3)]
        [DataRow(Geometry.Dodecahedron, 20, 12, 5)]
        [DataRow(Geometry.Icosahedron, 12, 20, 3)]
        public void Create_HasExpectedShape(Geometry geometry, int vertexCount, int faceCount, int sides)
        {
            (Vector3[] vertices, int[][] faces) = PlatonicSolids.Create(geometry);

            Assert.HasCount(vertexCount, vertices);
            Assert.HasCount(faceCount, faces);
            Assert.IsTrue(faces.All(f => f.Length == sides));
        }

        /// <summary>
        /// Each face's vertices are in cyclic order: consecutive vertices are joined by an edge of the solid,
        /// so every side has the same length, and no side is a diagonal.
        /// </summary>
        [TestMethod]
        [DataRow(Geometry.Tetrahedron)]
        [DataRow(Geometry.Cube)]
        [DataRow(Geometry.Octahedron)]
        [DataRow(Geometry.Dodecahedron)]
        [DataRow(Geometry.Icosahedron)]
        public void Create_FacesAreRegularPolygonsInOrder(Geometry geometry)
        {
            (Vector3[] vertices, int[][] faces) = PlatonicSolids.Create(geometry);
            float edge = Vector3.Distance(vertices[faces[0][0]], vertices[faces[0][1]]);

            foreach (int[] face in faces)
                for (int i = 0; i < face.Length; i++)
                    Assert.AreEqual(edge, Vector3.Distance(vertices[face[i]], vertices[face[(i + 1) % face.Length]]), 1e-5f);

            foreach (Vector3 v in vertices)
                Assert.AreEqual(1f, v.Length(), 1e-6f);
        }

        [TestMethod]
        public void Create_RejectsNonSolids()
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PlatonicSolids.Create(Geometry.Projection));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PlatonicSolids.Create(Geometry.Unknown));
        }
    }
}
