namespace Pero.Engine.Spelling.Kinematics;

/// <summary>
/// Physical 2D keyboard coordinate and biomechanical assignment (hand, finger, mirror key)
/// for a canonical alphabet character.
/// </summary>
public readonly record struct KeyboardKeyGeometry
{
    public const byte UnassignedFinger = 255;

    public KeyboardKeyGeometry(
        float x,
        float y,
        bool isRightHand,
        byte fingerId = UnassignedFinger,
        char mirrorChar = '\0')
    {
        X = x;
        Y = y;
        IsRightHand = isRightHand;
        FingerId = fingerId;
        MirrorChar = mirrorChar;
    }

    public float X { get; }
    public float Y { get; }
    public bool IsRightHand { get; }
    public byte FingerId { get; }
    public char MirrorChar { get; }
}
