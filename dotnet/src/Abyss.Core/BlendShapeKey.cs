namespace Abyss.Core;

/// <summary>
/// A blend shape of a model, as the build writes a key of each from the model's sidecar beside its
/// clips' and meshes' keys: <c>Addresses.Face.BlendShapes.Smile</c>, which sets its weight through
/// <see cref="World.BlendShapes"/>. A shape renamed or taken out of the model is then a build error
/// where its key is used, rather than a weight that sets nothing.
/// </summary>
/// <param name="Name">What the model calls it.</param>
/// <param name="Index">Its place among its mesh's shapes, which a weight is set at with nothing looked up; -1 where the model's meshes have it in different places, and it is found by its name.</param>
/// <param name="Model">The identity of the model it is a shape of, thirty-two hexadecimal digits. On another model's meshes the key finds a shape by its name, never another shape at its place.</param>
public readonly record struct BlendShapeKey(string Name, int Index, string Model);
