namespace Tallgrass.Core;

/// <summary>Test helper (OPS-20 / TGC-17, moved out of src): several regions, each read-only; the first that holds the whole range answers.</summary>
public sealed class CompositeGameMemory(IReadOnlyList<IReadOnlyGameMemory> regions) : IReadOnlyGameMemory
{
    public bool TryRead(uint address, Span<byte> destination)
    {
        foreach (var region in regions)
        {
            if (region.TryRead(address, destination))
            {
                return true;
            }
        }

        return false;
    }
}
