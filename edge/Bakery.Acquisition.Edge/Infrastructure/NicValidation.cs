using System.Net.NetworkInformation;
using Bakery.Acquisition.Edge.Contracts;

namespace Bakery.Acquisition.Edge.Infrastructure;

public interface INicValidator
{
    NicValidationSnapshot Validate(string hostNic);
}

public sealed class WindowsNicValidator : INicValidator
{
    private readonly ILogger<WindowsNicValidator> _logger;

    public WindowsNicValidator(ILogger<WindowsNicValidator> logger)
    {
        _logger = logger;
    }

    public NicValidationSnapshot Validate(string hostNic)
    {
        if (string.IsNullOrWhiteSpace(hostNic))
        {
            return new NicValidationSnapshot(
                HostNic: string.Empty,
                Found: false,
                IsUp: null,
                LinkSpeedMbps: null,
                JumboFramesValidated: null,
                ReceiveBuffers: null,
                Status: "Host NIC is not configured.",
                Warnings: new[] { "HostNic option is empty." });
        }

        var all = NetworkInterface.GetAllNetworkInterfaces();
        var nic = all.FirstOrDefault(x =>
            string.Equals(x.Name, hostNic, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(x.Description, hostNic, StringComparison.OrdinalIgnoreCase) ||
            x.Name.Contains(hostNic, StringComparison.OrdinalIgnoreCase) ||
            x.Description.Contains(hostNic, StringComparison.OrdinalIgnoreCase));

        if (nic is null)
        {
            _logger.LogWarning("Configured camera NIC {HostNic} was not found on this host.", hostNic);
            return new NicValidationSnapshot(
                HostNic: hostNic,
                Found: false,
                IsUp: null,
                LinkSpeedMbps: null,
                JumboFramesValidated: null,
                ReceiveBuffers: null,
                Status: "NIC not found on this host. This is expected in the sandbox but blocks hardware validation.",
                Warnings: new[] { $"NIC '{hostNic}' not found; validate the isolated camera subnet on the Edge PC." });
        }

        var speedMbps = nic.Speed > 0 ? nic.Speed / 1_000_000 : (long?)null;
        var warnings = new List<string>();
        if (nic.OperationalStatus != OperationalStatus.Up)
        {
            warnings.Add($"NIC '{hostNic}' is {nic.OperationalStatus}, not Up.");
        }

        if (speedMbps.HasValue && speedMbps.Value < 1000)
        {
            warnings.Add($"NIC '{hostNic}' link speed is {speedMbps} Mbps; Ruler requires validated Gigabit Ethernet.");
        }

        warnings.Add("Jumbo frame setting cannot be proven by portable .NET APIs; validate >4200 byte MTU on the Edge PC.");
        warnings.Add("NIC receive buffer depth cannot be proven by portable .NET APIs; validate receive buffers >=512 using vendor driver tools or PowerShell.");

        return new NicValidationSnapshot(
            HostNic: hostNic,
            Found: true,
            IsUp: nic.OperationalStatus == OperationalStatus.Up,
            LinkSpeedMbps: speedMbps,
            JumboFramesValidated: null,
            ReceiveBuffers: null,
            Status: warnings.Count == 0 ? "NIC present and basic link checks passed." : "NIC present but industrial tuning requires validation.",
            Warnings: warnings);
    }
}
