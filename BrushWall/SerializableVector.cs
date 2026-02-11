using System.Text.Json.Serialization;
using CounterStrikeSharp.API.Modules.Utils;

namespace BrushWall;

public class SerializableVector
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }

    public SerializableVector()
    {
        X = 0;
        Y = 0;
        Z = 0;
    }

    public SerializableVector(float? x, float? y, float? z)
    {
        X = x ?? 0;
        Y = y ?? 0;
        Z = z ?? 0;
    }

    #region Operators

    public float this[int i]
    {
        get
        {
            switch (i)
            {
                case 0:
                    return X;
                case 1:
                    return Y;
                case 2:
                    return Z;
            }

            return 0;
        }
        set
        {
            switch (i)
            {
                case 0:
                    X = value;
                    break;
                case 1:
                    Y = value;
                    break;
                case 2:
                    Z = value;
                    break;
            }
        }
    }

    public static implicit operator SerializableVector(Vector other)
    {
        return new SerializableVector(other.X, other.Y, other.Z);
    }

    public static implicit operator Vector(SerializableVector v)
    {
        return new Vector(v.X, v.Y, v.Z);
    }

    public static SerializableVector operator +(SerializableVector a, SerializableVector b)
    {
        return new SerializableVector(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    }

    public static SerializableVector operator -(SerializableVector a, SerializableVector b)
    {
        return new SerializableVector(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    }

    public static SerializableVector operator -(SerializableVector a)
    {
        return new SerializableVector(-a.X, -a.Y, -a.Z);
    }

    public static SerializableVector operator *(SerializableVector a, float b)
    {
        return new SerializableVector(a.X * b, a.Y * b, a.Z * b);
    }

    public static SerializableVector operator /(SerializableVector a, float b)
    {
        return new SerializableVector(a.X / b, a.Y / b, a.Z / b);
    }

    #endregion

    public override string ToString()
    {
        return $"({X}, {Y}, {Z})";
    }
}