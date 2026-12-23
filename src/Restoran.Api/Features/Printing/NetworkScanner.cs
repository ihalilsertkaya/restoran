using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Restoran.Api.Features.Printing;

/// <summary>Taramada bulunan bir cihaz.</summary>
public sealed record ScannedDevice(
    string Ip,
    string? HostName,
    string? Mac,
    int[] OpenPorts,
    /// <summary>Durum sorgusuna yazıcı gibi cevap veren ham yazdırma portu (yoksa null).</summary>
    int? PrinterPort)
{
    /// <summary>ESC/POS durum sorgusuna cevap veren fiş yazıcısı.</summary>
    public bool IsPrinter => PrinterPort is not null;

    /// <summary>IPP (631) açık: normal ağ yazıcısı (A4, mürekkep/lazer). Fiş yazıcısı değildir.</summary>
    public bool IsNetworkPrinter => !IsPrinter && OpenPorts.Contains(631);
}

public sealed record ScanResult(string[] Subnets, ScannedDevice[] Devices);

/// <summary>
/// Yerel ağı tarar: açık portları bulur, ham yazdırma portlarında ESC/POS durum sorgusuyla
/// cihazın gerçekten fiş yazıcısı olup olmadığını anlar.
/// </summary>
public static class NetworkScanner
{
    /// <summary>Ham (ESC/POS) yazdırma için yaygın portlar.</summary>
    public static readonly int[] RawPrintPorts = [9100, 9101, 9102, 9103];

    /// <summary>Yazıcılarda sık görülen diğer portlar: web ayar sayfası, LPD, IPP.</summary>
    public static readonly int[] PrinterInfoPorts = [80, 515, 631];

    /// <summary>"Tüm cihazlar" taramasında cihazı fark etmek için bakılan genel portlar.</summary>
    public static readonly int[] CommonPorts = [22, 53, 139, 443, 445, 554, 3389, 5000, 8080, 62078];

    private const int MaxHosts = 1024;

    public static async Task<ScanResult> ScanLocalNetworkAsync(bool allDevices, IReadOnlyCollection<int> extraPorts, CancellationToken ct)
    {
        var subnets = LocalSubnets();
        var hosts = subnets.SelectMany(s => s.Hosts()).Distinct().Take(MaxHosts).ToList();
        var devices = await ScanHostsAsync(hosts, allDevices, extraPorts, TimeSpan.FromMilliseconds(600), ct);
        return new ScanResult(subnets.Select(s => s.ToString()).ToArray(), devices);
    }

    /// <summary>Verilen adresleri tarar. Testler bu metodu doğrudan kullanır.</summary>
    public static async Task<ScannedDevice[]> ScanHostsAsync(
        IReadOnlyCollection<IPAddress> hosts, bool allDevices, IReadOnlyCollection<int> extraPorts, TimeSpan connectTimeout, CancellationToken ct)
    {
        var rawPorts = RawPrintPorts.Concat(extraPorts).Distinct().ToArray();
        var ports = rawPorts.Concat(PrinterInfoPorts).Concat(allDevices ? CommonPorts : []).Distinct().ToArray();

        var open = new ConcurrentDictionary<IPAddress, ConcurrentBag<int>>();
        var printerPorts = new ConcurrentDictionary<IPAddress, int>();
        var alive = new ConcurrentDictionary<IPAddress, bool>();

        // 1) Yalnızca bağlantı denemesi: hiçbir cihaza veri gönderilmez.
        var probes = hosts.SelectMany(h => ports.Select(p => (Host: h, Port: p)));
        await Parallel.ForEachAsync(probes, new ParallelOptions { MaxDegreeOfParallelism = 200, CancellationToken = ct }, async (probe, token) =>
        {
            if (await CanConnectAsync(probe.Host, probe.Port, connectTimeout, token))
                open.GetOrAdd(probe.Host, _ => []).Add(probe.Port);
        });

        // 2) Ham yazdırma portu açık cihazlara ESC/POS durum sorgusu. IPP (631) açık olanlar
        // normal (A4) ağ yazıcısıdır; onlara bayt göndermek boş sayfa bastırabileceği için atlanır.
        var candidates = open
            .Where(kv => !kv.Value.Contains(631))
            .SelectMany(kv => kv.Value.Where(rawPorts.Contains).Distinct().Select(p => (Host: kv.Key, Port: p)));
        await Parallel.ForEachAsync(candidates, new ParallelOptions { MaxDegreeOfParallelism = 32, CancellationToken = ct }, async (c, token) =>
        {
            if (await RespondsLikeReceiptPrinterAsync(c.Host, c.Port, connectTimeout, token))
                printerPorts.AddOrUpdate(c.Host, c.Port, (_, existing) => Math.Min(existing, c.Port));
        });

        if (allDevices)
        {
            // Portu kapalı ama ping'e cevap veren cihazlar (telefon, tablet vb.)
            await Parallel.ForEachAsync(hosts.Where(h => !open.ContainsKey(h)), new ParallelOptions { MaxDegreeOfParallelism = 64, CancellationToken = ct }, async (host, token) =>
            {
                if (await PingAsync(host, token))
                    alive[host] = true;
            });
        }

        var found = open.Keys.Concat(allDevices ? alive.Keys : []).Distinct().ToList();
        var macs = ReadArpTable();
        var names = new ConcurrentDictionary<IPAddress, string>();
        await Parallel.ForEachAsync(found, new ParallelOptions { MaxDegreeOfParallelism = 32, CancellationToken = ct }, async (host, token) =>
        {
            if (await ReverseDnsAsync(host, token) is { } name)
                names[host] = name;
        });

        return found
            .Select(h => new ScannedDevice(
                h.ToString(),
                names.GetValueOrDefault(h),
                macs.GetValueOrDefault(h.ToString()),
                open.TryGetValue(h, out var p) ? p.Distinct().Order().ToArray() : [],
                printerPorts.TryGetValue(h, out var pp) ? pp : null))
            // Yazıcı taramasında yalnızca yazdırma portu açık cihazlar listelenir.
            .Where(d => allDevices || d.IsPrinter || d.IsNetworkPrinter || d.OpenPorts.Any(rawPorts.Contains))
            .OrderByDescending(d => d.IsPrinter)
            .ThenBy(d => IpSortKey(d.Ip))
            .ToArray();
    }

    private static async Task<bool> CanConnectAsync(IPAddress host, int port, TimeSpan timeout, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        using var client = new TcpClient(host.AddressFamily);
        try
        {
            await client.ConnectAsync(host, port, cts.Token);
            return true;
        }
        catch (Exception e) when (e is SocketException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return false;
        }
    }

    private static async Task<bool> RespondsLikeReceiptPrinterAsync(IPAddress host, int port, TimeSpan timeout, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        using var client = new TcpClient(host.AddressFamily);
        try
        {
            await client.ConnectAsync(host, port, cts.Token);
            await using var stream = client.GetStream();
            return await PrinterStatus.LooksLikePrinterAsync(stream, ct);
        }
        catch (Exception e) when (e is SocketException or IOException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return false;
        }
    }

    private static async Task<bool> PingAsync(IPAddress host, CancellationToken ct)
    {
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(host, TimeSpan.FromMilliseconds(700), cancellationToken: ct);
            return reply.Status == IPStatus.Success;
        }
        catch (Exception e) when (e is PingException or InvalidOperationException or NotSupportedException)
        {
            return false;
        }
    }

    private static async Task<string?> ReverseDnsAsync(IPAddress host, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(1));
        try
        {
            var entry = await Dns.GetHostEntryAsync(host.ToString(), cts.Token);
            return string.IsNullOrWhiteSpace(entry.HostName) || entry.HostName == host.ToString() ? null : entry.HostName;
        }
        catch (Exception e) when (e is SocketException or OperationCanceledException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Linux'ta /proc/net/arp'tan IP → MAC eşlemesi. Başka sistemlerde boş döner.</summary>
    private static Dictionary<string, string> ReadArpTable()
    {
        const string path = "/proc/net/arp";
        if (!OperatingSystem.IsLinux() || !File.Exists(path))
            return [];
        try
        {
            return ParseArpTable(File.ReadAllLines(path));
        }
        catch (IOException)
        {
            return [];
        }
    }

    public static Dictionary<string, string> ParseArpTable(IEnumerable<string> lines)
    {
        var result = new Dictionary<string, string>();
        foreach (var line in lines.Skip(1))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 4 && parts[3] != "00:00:00:00:00:00")
                result[parts[0]] = parts[3].ToUpperInvariant();
        }
        return result;
    }

    /// <summary>Bilgisayarın bağlı olduğu yerel IPv4 ağları (Tailscale/VPN ve link-local hariç).</summary>
    public static List<Subnet> LocalSubnets()
    {
        var result = new List<Subnet>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up
                || nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                continue;
            foreach (var address in nic.GetIPProperties().UnicastAddresses)
            {
                if (address.Address.AddressFamily != AddressFamily.InterNetwork || !Subnet.IsLan(address.Address))
                    continue;
                result.Add(Subnet.Around(address.Address, address.PrefixLength));
            }
        }
        return result.DistinctBy(s => s.ToString()).ToList();
    }

    private static uint IpSortKey(string ip) =>
        IPAddress.TryParse(ip, out var a) ? Subnet.ToUInt(a) : uint.MaxValue;
}

/// <summary>Taranacak IPv4 ağı. Çok büyük ağlarda yalnızca bilgisayarın kendi /24'ü taranır.</summary>
public sealed record Subnet(IPAddress Network, int PrefixLength)
{
    public static Subnet Around(IPAddress address, int prefixLength)
    {
        var prefix = Math.Clamp(prefixLength, 24, 30);
        var mask = prefix == 0 ? 0u : uint.MaxValue << (32 - prefix);
        return new Subnet(FromUInt(ToUInt(address) & mask), prefix);
    }

    /// <summary>Özel ağ adresi mi (10/8, 172.16/12, 192.168/16)? Tailscale (100.64/10) ve link-local hariç.</summary>
    public static bool IsLan(IPAddress address)
    {
        var b = address.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
    }

    public IEnumerable<IPAddress> Hosts()
    {
        var start = ToUInt(Network);
        var count = 1u << (32 - PrefixLength);
        for (var i = 1u; i < count - 1; i++)
            yield return FromUInt(start + i);
    }

    public bool Contains(IPAddress address)
    {
        var mask = uint.MaxValue << (32 - PrefixLength);
        return (ToUInt(address) & mask) == ToUInt(Network);
    }

    public override string ToString() => $"{Network}/{PrefixLength}";

    public static uint ToUInt(IPAddress a)
    {
        var b = a.GetAddressBytes();
        return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
    }

    public static IPAddress FromUInt(uint v) =>
        new([(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v]);
}
