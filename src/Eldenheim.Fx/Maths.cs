using System;
using Eldenheim.Sim;

namespace Eldenheim.Fx
{
    /// <summary>A colour, or any four numbers.</summary>
    public struct Vec4
    {
        public float X, Y, Z, W;

        public Vec4(float x, float y, float z, float w)
        {
            X = x;
            Y = y;
            Z = z;
            W = w;
        }

        public static Vec4 All(float v) => new Vec4(v, v, v, v);
        public static Vec4 operator *(Vec4 a, Vec4 b) => new Vec4(a.X * b.X, a.Y * b.Y, a.Z * b.Z, a.W * b.W);
        public Vec4 Clamp01() => new Vec4(One(X), One(Y), One(Z), One(W));
        private static float One(float v) => Math.Max(0f, Math.Min(1f, v));
    }

    /// <summary>A rotation, multiplied as Unity's: (a * b) turns by b, then by a.</summary>
    public struct Quat
    {
        public float X, Y, Z, W;

        public Quat(float x, float y, float z, float w)
        {
            X = x;
            Y = y;
            Z = z;
            W = w;
        }

        public static readonly Quat Identity = new Quat(0f, 0f, 0f, 1f);

        public static Quat operator *(Quat a, Quat b) => new Quat(
            a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
            a.W * b.Y + a.Y * b.W + a.Z * b.X - a.X * b.Z,
            a.W * b.Z + a.Z * b.W + a.X * b.Y - a.Y * b.X,
            a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);

        public static Vec3 operator *(Quat q, Vec3 v)
        {
            var u = new Vec3(q.X, q.Y, q.Z);
            return 2f * u.Dot(v) * u + (q.W * q.W - u.Dot(u)) * v + 2f * q.W * Cross(u, v);
        }

        /// <summary>Between two (or past them), the short way.</summary>
        public static Quat Lerp(Quat a, Quat b, float t)
        {
            float s = a.X * b.X + a.Y * b.Y + a.Z * b.Z + a.W * b.W < 0f ? -t : t, k = 1f - t;
            float x = a.X * k + b.X * s, y = a.Y * k + b.Y * s, z = a.Z * k + b.Z * s, w = a.W * k + b.W * s, l = (float)Math.Sqrt(x * x + y * y + z * z + w * w);
            return l < 1e-6f ? a : new Quat(x / l, y / l, z / l, w / l);
        }

        public Quat Inverse() => new Quat(-X, -Y, -Z, W);

        public static Vec3 Cross(Vec3 a, Vec3 b) => new Vec3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

        public static Quat Axis(Vec3 axis, float degrees)
        {
            float half = degrees * (float)Math.PI / 360f, s = (float)Math.Sin(half);
            return new Quat(axis.X * s, axis.Y * s, axis.Z * s, (float)Math.Cos(half));
        }

        /// <summary>Degrees about Z, then X, then Y.</summary>
        public static Quat Euler(float x, float y, float z) => Axis(Vec3.UnitY, y) * Axis(new Vec3(1f, 0f, 0f), x) * Axis(Vec3.UnitZ, z);

        /// <summary>Its Z along `forward`, its Y as near `up` as can be.</summary>
        public static Quat Look(Vec3 forward, Vec3 up)
        {
            Vec3 z = forward.NormalizeOrZero();
            Vec3 x = Cross(up, z).NormalizeOrZero();
            if (z == Vec3.Zero)
            {
                return Identity;
            }
            if (x == Vec3.Zero)
            {
                x = Cross(Math.Abs(z.Y) < 0.9f ? Vec3.UnitY : Vec3.UnitZ, z).Normalize();
            }
            Vec3 y = Cross(z, x);
            // From the matrix with x, y and z as its columns.
            float t = x.X + y.Y + z.Z, s;
            if (t > 0f)
            {
                s = 0.5f / (float)Math.Sqrt(t + 1f);
                return new Quat((y.Z - z.Y) * s, (z.X - x.Z) * s, (x.Y - y.X) * s, 0.25f / s);
            }
            if (x.X > y.Y && x.X > z.Z)
            {
                s = 2f * (float)Math.Sqrt(1f + x.X - y.Y - z.Z);
                return new Quat(0.25f * s, (y.X + x.Y) / s, (z.X + x.Z) / s, (y.Z - z.Y) / s);
            }
            if (y.Y > z.Z)
            {
                s = 2f * (float)Math.Sqrt(1f + y.Y - x.X - z.Z);
                return new Quat((y.X + x.Y) / s, 0.25f * s, (z.Y + y.Z) / s, (z.X - x.Z) / s);
            }
            s = 2f * (float)Math.Sqrt(1f + z.Z - x.X - y.Y);
            return new Quat((z.X + x.Z) / s, (z.Y + y.Z) / s, 0.25f * s, (x.Y - y.X) / s);
        }
    }
}
