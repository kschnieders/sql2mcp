namespace Sql2Mcp;

/// <summary>
/// Confirms on a <see cref="GateAttribute"/> type that a column with a sensitive-sounding name
/// (such as <c>Token</c> or <c>IBAN</c>) is exposed on purpose. This removes the startup warning.
/// </summary>
/// <remarks>
/// On records with constructor parameters, the attribute can go directly on the parameter.
/// </remarks>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter, AllowMultiple = false)]
public sealed class AllowSensitiveAttribute : Attribute;
