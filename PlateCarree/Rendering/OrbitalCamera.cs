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
        /// <summary>r</summary>
        public float Radius
        {
            get => radius;
            set
            {
                if (value >= MinRadius)
                    SetField(ref radius, value);
            }
        }

        private float inclination;
        /// <summary>theta, in degrees.</summary>
        public float Inclination
        {
            get => inclination;
            set => SetField(ref inclination, value);
        }

        private float azimuth;
        /// <summary>phi, in degrees.</summary>
        public float Azimuth
        {
            get => azimuth;
            set => SetField(ref azimuth, value);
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

            Matrix4x4 transformation = Matrix4x4.Identity;
            transformation *= Matrix4x4.CreateTranslation(0, -Radius, 0);
            transformation *= Matrix4x4.CreateTranslation(-focus);
            transformation *= Matrix4x4.CreateRotationZ(MathF.PI * Inclination / 180.0f);
            transformation *= Matrix4x4.CreateRotationX(MathF.PI * Azimuth / 180.0f);
            transformation *= Matrix4x4.CreateTranslation(focus);

            Vector4 position4 = Vector4.Transform(new Vector4(focus, 1.0f), transformation);
            Vector3 position = new Vector3(position4.X, position4.Y, position4.Z);

            Matrix4x4 viewMatrix = LockToFocus
                ? Matrix4x4.CreateLookAt(position, focus, upDirection)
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
