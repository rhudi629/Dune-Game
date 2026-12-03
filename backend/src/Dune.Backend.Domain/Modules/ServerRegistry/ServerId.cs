namespace Dune.Backend.Domain.Modules.ServerRegistry;

/// <summary>
/// Identifies one server process instance in the control plane.
/// A restarted process should register as a new instance unless a later
/// approved lifecycle design explicitly requires stable machine identity.
/// </summary>
public readonly record struct ServerId(Guid Value)
{
    public static ServerId New() => new(Guid.NewGuid());

    public bool IsEmpty => Value == Guid.Empty;

    public override string ToString() => Value.ToString("N");
}
