# AbyssPluginAttribute\<T\>

Class in `Abyss.Core`, from `Abyss.Core`.

Names a plugin the game plays with, as `abyss_ffi::plugin!` names a Rust one.

```csharp
public sealed class AbyssPluginAttribute<T> : AbyssPluginAttribute where T : IPlugin, new()
```

## Remarks

**Named, not found:** finding every [`IPlugin`](abyss.core.iplugin.md) would build a second time, in no order, the plugins another builds in the order it needs. A plugin that needs others builds them itself. Named plugins are built in no promised order, as Rust ones are.

Generic so the compiler checks it: a type that is not a plugin, or cannot be made without arguments, does not build.

## Type parameters

- `T`: The plugin.

## Properties

### Plugin

```csharp
public override Type Plugin { get; }
```

The plugin's type.

## Methods

### Create

```csharp
public override IPlugin Create()
```

Makes a fresh one.
