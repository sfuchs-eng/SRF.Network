# SRF.Network.Knx

KNX client library for KNX/IP Routing communication. Supports Group Read, Write, and Response with automatic DPT decoding. Does not depend on the Falcon SDK — use `SRF.Network.Knx.Falcon` for Falcon-based connectivity.

## Quick Start

```csharp
// In Program.cs / host setup
builder.Services.AddSingleton<IKnxMasterDataProvider, KnxMasterDataProvider>(); // see below
builder.AddKnxIpRouting("Knx");

// Inject and use
public class MyService(IKnxConnection knx)
{
    public Task StartAsync(CancellationToken ct) => knx.ConnectAsync();

    // Receive decoded group messages
    void Subscribe() => knx.MessageReceived += (_, e) =>
    {
        var ctx = e.KnxMessageContext;
        Console.WriteLine($"{ctx.GroupEventArgs!.DestinationAddress} = {ctx.DecodedValue}");
    };

    // Send a group write
    Task Send(GroupAddress ga, GroupValue value, CancellationToken ct) =>
        knx.SendMessageAsync(GroupMessageRequest.Write(ga, value), ct);
}
```

## `AddKnxIpRouting(name)` — What Gets Registered

- `IKnxConnection`: `KnxConnection`
- `IKnxBus`: `KnxIpRoutingBus` (UDP transport)
- `IDptResolver`: `KnxDptResolver`
- `IDptFactory`: `DptMemoryCache(DptFactory)`
- `IPdtEncoderFactory`: `PdtEncoderFactory`
- `IDptNumericInfoFactory`: `DptNumericInfoFactory`
- `IKnxConfigFactory`: `KnxConfigFactory`
- `DomainConfiguration`: loaded from `KnxConfiguration.EtsGAExportFile`
- `[FromKeyedServices(name)] IUdpMulticastClient`: `UdpMulticastClient`
- `[FromKeyedServices(name)] IUdpMessageQueue`: `UdpMessageQueue`
- `IHostedService`: `UdpConnectionManager` (reconnect + drain send queue)

## Consumer Must Register

### `IKnxMasterDataProvider`

Required by `IDptFactory` to resolve DPT encoders from the KNX master data XML. `SRF.Knx.Core` ships the abstract base class `SRF.Knx.Core.Master.KnxMasterDataProvider` — **the consumer application must provide a concrete implementation** and register it before calling `AddKnxIpRouting`.

Derive from the abstract base class and call the built-in `GetMasterDataFromFile` helper:

```csharp
using Microsoft.Extensions.Options;
using SRF.Knx.Config;
using SRF.Knx.Core.Master;

internal sealed class KnxMasterDataProvider(IOptions<KnxConfiguration> options)
    : KnxMasterDataProvider
{
    private KnxMasterData? _cache;

    public override KnxMasterData GetMasterData()
    {
        _cache ??= GetMasterDataFromFile(
            Path.Combine(options.Value.KnxMasterFolder, "knx_master.xml"));
        return _cache;
    }
}
```

Then register it before calling `AddKnxIpRouting`:

```csharp
services.AddSingleton<IKnxMasterDataProvider, KnxMasterDataProvider>();
services.AddKnxIpRouting("Knx");
```

The KNX master data folder is configurable via `Knx:System:KnxMasterFolder` (defaults to `%AppData%/knx-master`). Download the KNX master data XML from the KNX Association and place it there.

Breaking change: `SRF.Knx.Config` no longer copies `knx_master.xml` into consumer build output directories. Each consuming application must configure `Knx:System:KnxMasterFolder` to the installed ETS master-data location on the target system.

### `DomainConfiguration`

Required by `IDptResolver` to map group addresses to DPTs. Loaded automatically from `KnxConfiguration.EtsGAExportFile` by `AddKnxIpRouting` — no manual registration needed when using that extension.

## Configuration

```json
{
  "Knx": {
    "Connections": {
      "default": {
        "ConnectionString": "Type=IpRouting;KnxAddress=1.1.5"
      }
    },
    "System": {
      "EtsGAExportFile": "GroupAddressExport.xml",
      "KnxDomainConfigFile": "KnxDomainConfig.json",
      "KnxMasterFolder": "/etc/knx-master"
    }
  },
  "Udp": {
    "Connections": {
      "Knx": {
        "MulticastAddress": "224.0.23.12",
        "Port": 3671,
        "MulticastLoopback": false,
        "ConnectionManager": {
          "ReconnectInterval": "00:00:10",
          "AutoConnect": true
        }
      }
    }
  }
}
```

- `Knx:Connections:{name}:ConnectionString`: Falcon SDK syntax with `;`-separated `key=value` pairs. `KnxAddress` sets the local individual address used in outbound cEMI frames (default: `0.0.1`).
- `Knx:System:EtsGAExportFile`: Path to the ETS group address export XML file (required for DPT resolution).
- `Knx:System:KnxMasterFolder`: Folder containing `knx_master.xml` installed with ETS on the target system.
- `Udp:Connections:{name}`: UDP multicast address and port for KNX/IP Routing (standard: `224.0.23.12:3671`).
