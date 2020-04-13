using System;

namespace PlateCarree.Model.World
{
    public class ProjectionWorld : World
    {
        public ProjectionWorld(int numLongitudes, int numLatitudes)
        {
            Geometry = Geometry.Projection;

            Vertex v;
            VertexMap[v = new Vertex()
            {
                X = 0f,
                Y = 0f,
                Z = -1f
            }] = VertexMap.Count;
            VertexList.Add(v);
            for (int a = 1; a < numLatitudes - 1; a++)
                for (int o = 0; o < numLongitudes; o++)
                {
                    float longitude, latitude;
                    longitude = 2 * MathF.PI * o / (numLongitudes + 0.5f) - MathF.PI;
                    latitude = MathF.PI * a / (numLatitudes - 1) - MathF.PI / 2;

                    VertexMap[v = new Vertex()
                    {
                        X = MathF.Cos(latitude) * MathF.Cos(longitude),
                        Y = MathF.Cos(latitude) * MathF.Sin(longitude),
                        Z = MathF.Sin(latitude)
                    }] = VertexMap.Count;
                    VertexList.Add(v);
                }
            VertexMap[v = new Vertex()
            {
                X = 0f,
                Y = 0f,
                Z = 1f
            }] = VertexMap.Count;
            VertexList.Add(v);

            int i = 1, firstLongitude = i;
            while (i < numLongitudes)
                Faces.Add(new Face()
                {
                    A = 0,
                    B = i,
                    C = ++i
                });
            Faces.Add(new Face()
            {
                A = 0,
                B = i++,
                C = firstLongitude
            });
            for (int a = 1; a < numLatitudes - 1; a++, i++)
            {
                firstLongitude = i;
                for (int o = 1; o < numLongitudes; o++, i++)
                {
                    Faces.Add(new Face()
                    {
                        A = i - numLongitudes,
                        B = i,
                        C = i + 1
                    });
                    Faces.Add(new Face()
                    {
                        A = i + 1,
                        B = i + 1 - numLongitudes,
                        C = i - numLongitudes
                    });
                }
                Faces.Add(new Face()
                {
                    A = i - numLongitudes,
                    B = i,
                    C = firstLongitude
                });
                Faces.Add(new Face()
                {
                    A = firstLongitude,
                    B = firstLongitude - numLongitudes,
                    C = i + numLongitudes
                });
            }
            firstLongitude = i;
            while (i < numLongitudes)
                Faces.Add(new Face()
                {
                    A = i,
                    B = VertexList.Count - 1,
                    C = ++i
                });
            Faces.Add(new Face()
            {
                A = i,
                B = VertexList.Count - 1,
                C = firstLongitude
            });
        }
    }
}