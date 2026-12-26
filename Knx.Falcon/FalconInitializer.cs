using Knx.Falcon.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SRF.Knx.Config;
using KNX = Knx.Falcon;

namespace SRF.Network.Knx.Falcon;

/// <summary>
/// Initializations of the Falcon SDK that need to be completed prior instanciation of any Falcon SDK class.
/// </summary>
public class FalconInitializer
{
    public bool IsInitialized { get; private set; } = false;
    public bool IsSuccessfullyInitialized { get; private set; } = false;

    public FalconInitializer(
        IOptions<KnxSystemConfigOptions> options,
        IFalconLoggerFactory falconLoggerFactory,
        ILogger<FalconInitializer> logger
        )
    {
        KNX.Logging.Logger.Factory = falconLoggerFactory;

        var config = options.Value;

        if (IsInitialized)
            throw new ApplicationException($"{nameof(FalconInitializer)} must be used as singleton only.");
        bool success = true;

        // Breaking change note: knx_master.xml is expected at the externally configured folder,
        // not copied from SRF.Knx.Config into this application's output directory.
        var needKnxMasterFile = Path.Combine(config.KnxMasterFolder, "knx_master.xml");
        if (!File.Exists(needKnxMasterFile))
        {
            logger.LogWarning("Required KNX master data file not found at '{knxMasterFileName}'. Configure Knx:System:KnxMasterFolder to the installed ETS master data folder. Falcon SDK functionality might be limited.", needKnxMasterFile);
            success = false;
        }

        // Group address configuration ETS export available?
        if (!File.Exists(config.EtsGAExportFile))
        {
            logger.LogWarning("There's no '{groupAddressExport}' file. KNX message handling functionality gets limited.", config.EtsGAExportFile);
            success = false;
        }

        IsInitialized = true;
        IsSuccessfullyInitialized = success;
    }
}
