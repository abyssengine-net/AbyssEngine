namespace Abyss.Core.Tests;

/// <summary>
/// Puts <c>ReflectProbe</c>s on entities the only way one can get there: through its own default.
/// </summary>
/// <remarks>
/// The probe owns a Rust <c>String</c>, so a spawn that would make one out of zeroes is refused —
/// which is a rule tested on its own. These entities are spawned carrying a plain marker and given
/// the probe afterwards with <see cref="World.AddComponent"/>, which is how a Bevy or plugin
/// component reaches an entity from C#. They all end up in one table, so a query over the probe
/// sees them as one chunk.
/// </remarks>
internal static class ReflectProbes
{
    /// <summary>Spawns <paramref name="count"/> entities, each carrying a default probe.</summary>
    /// <returns>The entities, in the order they were spawned.</returns>
    public static ulong[] Spawn(World world, int count)
    {
        ComponentType<ProbeHost> host = world.RegisterComponent<ProbeHost>("ProbeHost");
        ComponentId probe = world.LayoutOf("ReflectProbe").Id;

        CommandBuffer commands = world.CreateCommandBuffer();
        ulong[] entities = commands.Spawn(world.CreateArchetype(host.Id), count).Entities.ToArray();
        world.Apply(commands);

        foreach (ulong entity in entities)
        {
            if (!world.AddComponent(entity, probe))
            {
                throw new InvalidOperationException($"Entity {entity} already had a probe.");
            }
        }

        return entities;
    }
}

/// <summary>A plain component for probe-carrying entities to be spawned with.</summary>
public struct ProbeHost
{
    /// <summary>Nothing; an entity has to carry something to be spawned.</summary>
    public int Unused;
}
