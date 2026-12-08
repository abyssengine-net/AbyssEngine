# NetMessageAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a struct as a message the game sends over the network: the build makes it one ([`INetMessage`](abyss.core.inetmessage.md)), so it can be sent with [`NetServer.Send`](abyss.core.netserver.md#sendt) and [`NetClient.Send`](abyss.core.netclient.md#sendt) and read with their `Received`.

```csharp
public sealed class NetMessageAttribute : Attribute
```

## Remarks

The struct is to be `partial` and hold only numbers, `bool`s, vectors, enums, fixed texts and structs of them. It crosses as its bytes, so a field the build warns holds a number of this running copy of the game alone (a [`ProcessLocalAttribute`](abyss.core.processlocalattribute.md) one, such as an [`EntityRef`](abyss.core.entityref.md)) reads as something else on the other side.

## Properties

### Channel

```csharp
public NetChannel Channel { get; set; }
```

How it is delivered: surely and in order unless it says.
