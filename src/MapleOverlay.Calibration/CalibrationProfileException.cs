namespace MapleOverlay.Calibration;

/// <summary>A calibration profile is invalid, or its files are missing or unreadable.</summary>
public sealed class CalibrationProfileException : Exception
{
    public CalibrationProfileException(string message)
        : base(message)
    {
    }

    public CalibrationProfileException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
