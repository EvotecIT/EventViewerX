#if !NET
namespace System.Runtime.CompilerServices;

/// <summary>Known to the compiler. .NET Framework has no copy of its own.</summary>
[AttributeUsage(AttributeTargets.Parameter)]
internal sealed class CallerArgumentExpressionAttribute : Attribute {
    public CallerArgumentExpressionAttribute(string parameterName) => ParameterName = parameterName;

    public string ParameterName { get; }
}
#endif
