namespace DRNumber;

/// <summary>Result policy used when an exact result is not representable.</summary>
public enum Rounding
{
    /// <summary>Nearest value over both modes (the policy of the arithmetic operators).</summary>
    BestFraction,
    /// <summary>Exact when representable, otherwise the nearest binary value. Bounded cost.</summary>
    Binary,
}

/// <summary>Thrown by the *Exact methods when the result would have to be rounded.</summary>
public sealed class InexactResultException : ArithmeticException
{
    /// <summary>Initializes the exception for a result that cannot be represented exactly.</summary>
    public InexactResultException() : base("The result is not exactly representable.") { }
}
