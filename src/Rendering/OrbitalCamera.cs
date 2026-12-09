using System;
using System.ComponentModel;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace PlateCarree.Rendering
{
    /// <summary>
    /// A camera that orbits a focus point at a given radius.
    /// </summary>
    public sealed class OrbitalCamera : INotifyPropertyChanged
    {
        private Vector3 outDirection = new Vector3(1, 0, 0);
        private Vector3 upDirection = new Vector3(0, 0, 1);
        private Vector3 rightDirection = new Vector3(0, 1, 0);

        private float minRadius = 2;
        public float MinRadius
        {
            get => minRadius;
            set
            {
                if (SetField(ref minRadius, value) && Radius < MinRadius)
                    Radius = MinRadius;
            }
        }

        private float maxRadius = float.MaxValue;
        /// <summary>The furthest the camera can be from the focus: a larger <see cref="Radius"/> stops here.</summary>
        public float MaxRadius
        {
            get => maxRadius;
            set
            {
                if (SetField(ref maxRadius, value) && Radius > MaxRadius)
                    Radius = MaxRadius;
            }
        }

        /// <summary>
        /// Sets <see cref="MinRadius"/> and <see cref="MaxRadius"/> together and moves the camera into the new range,
        /// in whichever order keeps the radius valid throughout (setting them one at a time could briefly have the
        /// minimum above the maximum).
        /// </summary>
        public void SetRadiusRange(float min, float max)
        {
            if (!(max >= min))
                throw new ArgumentOutOfRangeException(nameof(max), max, "The maximum can't be below the minimum.");
            if (min > MaxRadius)
            {
                MaxRadius = max;
                MinRadius = min;
            }
            else
            {
                MinRadius = min;
                MaxRadius = max;
            }
        }

        private bool lockToFocus = true;
        public bool LockToFocus
        {
            get => lockToFocus;
            set => SetField(ref lockToFocus, value);
        }

        private float focusX;
        public float FocusX
        {
            get => focusX;
            set => SetField(ref focusX, value);
        }

        private float focusY;
        public float FocusY
        {
            get => focusY;
            set => SetField(ref focusY, value);
        }

        private float focusZ;
        public float FocusZ
        {
            get => focusZ;
            set => SetField(ref focusZ, value);
        }

        private float radius = 4;
        /// <summary>
        /// Distance from the focus point. A value below <see cref="MinRadius"/> is ignored, and one above
        /// <see cref="MaxRadius"/> stops at it.
        /// </summary>
        public float Radius
        {
            get => radius;
            set
            {
                if (value >= MinRadius)
                    SetField(ref radius, MathF.Min(value, MaxRadius));
            }
        }

        private float latitude;
        /// <summary>
        /// Latitude of the camera around the focus, in degrees: 90 looks down on the north pole (+Z),
        /// −90 up at the south pole.
        /// </summary>
        public float Latitude
        {
            get => latitude;
            set => SetField(ref latitude, Math.Clamp(value, -90f, 90f));
        }

        private float longitude;
        /// <summary>
        /// Longitude of the camera around the focus, in degrees, measured like the map's: 0 is on the +X axis,
        /// 90 on +Y. The point at this latitude and longitude is in the centre of the view.
        /// </summary>
        public float Longitude
        {
            get => longitude;
            set => SetField(ref longitude, value);
        }

        public void Rotate(float pitch, float roll, float yaw)
        {
            Rotate(Matrix4x4.CreateFromYawPitchRoll(yaw, pitch, roll));
        }

        internal void Rotate(Matrix4x4 delta)
        {
            Vector3 outDir = Vector3.Normalize(Vector3.TransformNormal(outDirection, delta));
            Vector3 upDir = Vector3.Normalize(Vector3.TransformNormal(upDirection, delta));

            Vector3 rightDir = Vector3.Cross(outDir, upDir);

            // Ensure all three vectors are orthogonal...
            upDir = Vector3.Cross(rightDir, outDir);

            outDirection = outDir;
            upDirection = upDir;
            rightDirection = rightDir;
        }

        /// <summary>
        /// The view matrix, transposed for upload to an HLSL constant buffer.
        /// </summary>
        internal Matrix4x4 GetViewMatrix()
        {
            Vector3 focus = new Vector3(FocusX, FocusY, FocusZ);

            // Place the camera on a sphere around the focus. Up is the local "north" direction, so the view never
            // degenerates at the poles (a fixed +Z up would be parallel to the view direction there).
            float lat = MathF.PI * Latitude / 180f, lon = MathF.PI * Longitude / 180f;
            Vector3 outward = new Vector3(MathF.Cos(lat) * MathF.Cos(lon), MathF.Cos(lat) * MathF.Sin(lon), MathF.Sin(lat));
            Vector3 north = new Vector3(-MathF.Sin(lat) * MathF.Cos(lon), -MathF.Sin(lat) * MathF.Sin(lon), MathF.Cos(lat));
            Vector3 position = focus + Radius * outward;

            Matrix4x4 viewMatrix = LockToFocus
                ? Matrix4x4.CreateLookAt(position, focus, north)
                : Matrix4x4.CreateLookAt(position, position + outDirection, upDirection);

            return Matrix4x4.Transpose(viewMatrix);
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private bool SetField<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
        {
            if (Equals(field, value))
                return false;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            return true;
        }
    }
}
