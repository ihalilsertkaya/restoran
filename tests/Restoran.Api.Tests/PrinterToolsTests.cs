using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using Restoran.Api.Domain;
using Restoran.Api.Features.Printing;

namespace Restoran.Api.Tests;

public class PrinterToolsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData(0x12, true)]
    [InlineData(0x16, true)] // gerçek XP-Q805K cevabı
    [InlineData(0x1E, true)]
    [InlineData(0x00, false)]
    [InlineData(0xFF, false)]
    [InlineData(0x48, false)] // 'H' — ör. bir HTTP sunucusunun cevabı
    public void Status_byte_format_is_checked(byte value, bool valid) =>
        Assert.Equal(valid, PrinterStatus.IsValidStatusByte(value));

    [Fact]
    public void Status_bytes_are_decoded()
    {
        var ok = PrinterStatus.Parse(0x16, 0x12, 0x12, 0x12);
        Assert.Equal("Hazır", ok.Summary);
        Assert.True(ok.Online);

        var paperOut = PrinterStatus.Parse(0x1E, 0x32, 0x12, 0x72);
        Assert.True(paperOut.PaperEnd);
        Assert.False(paperOut.Online);
        Assert.Equal("Kağıt bitti", paperOut.Summary);

        Assert.Equal("Kapak açık", PrinterStatus.Parse(0x1E, 0x16, 0x12, 0x12).Summary);
        Assert.Equal("Hazır (kağıt azaldı)", PrinterStatus.Parse(0x12, 0x12, 0x12, 0x1E).Summary);
        Assert.Equal("Kesici hatası", PrinterStatus.Parse(0x1E, 0x52, 0x1A, 0x12).Summary);
    }

    [Fact]
    public void Subnet_is_limited_to_a_24_and_excludes_vpn_addresses()
    {
        var subnet = Subnet.Around(IPAddress.Parse("192.168.1.128"), 16);
        Assert.Equal("192.168.1.0/24", subnet.ToString());
        Assert.Equal(254, subnet.Hosts().Count());
        Assert.True(subnet.Contains(IPAddress.Parse("192.168.1.103")));
        Assert.False(subnet.Contains(IPAddress.Parse("192.168.2.1")));

        Assert.True(Subnet.IsLan(IPAddress.Parse("10.0.0.5")));
        Assert.True(Subnet.IsLan(IPAddress.Parse("172.20.1.1")));
        Assert.False(Subnet.IsLan(IPAddress.Parse("100.98.227.10"))); // Tailscale
        Assert.False(Subnet.IsLan(IPAddress.Parse("169.254.10.1")));
    }

    [Fact]
    public void Arp_table_is_parsed()
    {
        var table = NetworkScanner.ParseArpTable([
            "IP address       HW type     Flags       HW address            Mask     Device",
            "192.168.1.103    0x1         0x2         00:61:68:b9:40:40     *        wlp3s0",
            "192.168.1.104    0x1         0x0         00:00:00:00:00:00     *        wlp3s0",
        ]);
        Assert.Equal("00:61:68:B9:40:40", table["192.168.1.103"]);
        Assert.False(table.ContainsKey("192.168.1.104"));
    }

    [Fact]
    public async Task Scan_tells_receipt_printers_apart_from_other_open_ports()
    {
        // 127.0.0.1 yerine 127.0.0.2: geliştirme bilgisayarında CUPS 127.0.0.1:631'i dinler ve
        // tarayıcı IPP açık cihazları (A4 yazıcı) bilerek durum sorgusundan muaf tutar.
        var host = IPAddress.Parse("127.0.0.2");
        using var printer = new StatusPrinter(host);
        using var silent = new SilentListener(host);

        var devices = await NetworkScanner.ScanHostsAsync(
            [host], allDevices: false, extraPorts: [printer.Port, silent.Port], TimeSpan.FromSeconds(1), CancellationToken.None);

        var device = Assert.Single(devices);
        Assert.True(device.IsPrinter);
        Assert.Equal(printer.Port, device.PrinterPort);
        Assert.Contains(silent.Port, device.OpenPorts);
    }

    [Fact]
    public async Task Status_endpoint_reports_printer_state()
    {
        using var printer = new StatusPrinter(IPAddress.Loopback, offline: 0x32, paper: 0x72); // kağıt bitti
        var admin = await factory.LoginAsync(UserRole.Admin);
        await UsePrinterAsync(admin, printer.Port);

        var status = await admin.GetFromJsonAsync<PrinterStatusInfo>("/api/settings/printing/status?target=Receipt", OrderFlowTests.Json);

        Assert.NotNull(status);
        Assert.True(status.PaperEnd);
        Assert.Equal("Kağıt bitti", status.Summary);
    }

    [Fact]
    public async Task Status_endpoint_rejects_devices_that_are_not_receipt_printers()
    {
        using var silent = new SilentListener(IPAddress.Loopback);
        var admin = await factory.LoginAsync(UserRole.Admin);
        await UsePrinterAsync(admin, silent.Port);

        var response = await admin.GetAsync("/api/settings/printing/status?target=Receipt");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Printer_tools_are_admin_only()
    {
        var waiter = await factory.LoginAsync(UserRole.Waiter);
        var response = await waiter.PostAsJsonAsync("/api/settings/printing/scan", new { allDevices = false });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public void Xprinter_config_page_is_parsed()
    {
        var config = XprinterNetwork.ParseConfigPage(XprinterWeb.ConfigPage);

        Assert.NotNull(config);
        Assert.False(config.Dhcp);
        Assert.Equal("192.168.1.103", config.Ip);
        Assert.Equal("255.255.255.0", config.Mask);
        Assert.Equal("192.168.1.1", config.Gateway);
        Assert.Null(XprinterNetwork.ParseConfigPage("<html>başka bir cihaz</html>"));
    }

    [Fact]
    public void Save_query_matches_the_printer_form()
    {
        var query = XprinterNetwork.BuildSaveQuery(new PrinterNetworkConfig(false, "192.168.1.150", "255.255.255.0", "192.168.1.1"));
        Assert.Equal(
            "dhcp_mode=0&IP_1=192&IP_2=168&IP_3=1&IP_4=150&MASK_1=255&MASK_2=255&MASK_3=255&MASK_4=0"
            + "&GW_IP_1=192&GW_IP_2=168&GW_IP_3=1&GW_IP_4=1&__use_dhcp=0&save=+Save+",
            query);

        Assert.Equal("dhcp_mode=1&DHCP_time=90&__use_dhcp=1&save=+Save+",
            XprinterNetwork.BuildSaveQuery(new PrinterNetworkConfig(true, "", "", "")));
    }

    [Theory]
    [InlineData("192.168.2.50", "255.255.255.0", "192.168.1.1")] // ağ geçidiyle aynı ağda değil
    [InlineData("192.168.1.255", "255.255.255.0", "192.168.1.1")]
    [InlineData("192.168.1.0", "255.255.255.0", "192.168.1.1")]
    [InlineData("127.0.0.5", "255.0.0.0", "127.0.0.1")]
    [InlineData("192.168.1.50", "255.0.255.0", "192.168.1.1")] // geçersiz maske
    [InlineData("192.168.1", "255.255.255.0", "192.168.1.1")]
    public void Unsafe_network_settings_are_rejected(string ip, string mask, string gateway) =>
        Assert.Throws<DomainException>(() => XprinterNetwork.Validate(new PrinterNetworkConfig(false, ip, mask, gateway)));

    [Fact]
    public async Task Network_settings_are_read_saved_and_printer_restarted()
    {
        using var web = new XprinterWeb();

        var config = await XprinterNetwork.ReadAsync("127.0.0.1", CancellationToken.None, web.Port);
        Assert.Equal("192.168.1.103", config.Ip);
        Assert.Equal("00:61:68:B9:40:40", config.Mac);

        await XprinterNetwork.ApplyAsync("127.0.0.1", config with { Ip = "192.168.1.150" }, CancellationToken.None, web.Port);

        Assert.Contains(web.Requests, r => r.StartsWith("/ip_config.htm?") && r.Contains("IP_4=150") && r.Contains("save="));
        Assert.Equal("/reset_prt.htm?reboot=Restart", web.Requests.Last());
    }

    private static async Task UsePrinterAsync(HttpClient admin, int port)
    {
        var settings = new
        {
            receiptHost = "127.0.0.1", receiptPort = port, kitchenHost = (string?)null, kitchenPort = 9100,
            paperWidth = 80, restaurantName = "Test Lokantası", receiptFooter = (string?)null,
        };
        (await admin.PutAsJsonAsync("/api/settings/printing", settings)).EnsureSuccessStatusCode();
    }
}

/// <summary>DLE EOT durum sorgularına cevap veren sahte fiş yazıcısı.</summary>
internal sealed class StatusPrinter : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly byte[] _answers;

    public StatusPrinter(IPAddress address, byte printer = 0x16, byte offline = 0x12, byte error = 0x12, byte paper = 0x12)
    {
        _listener = new TcpListener(address, 0);
        _answers = [printer, offline, error, paper];
        _listener.Start();
        _ = AcceptLoopAsync();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    private async Task AcceptLoopAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                _ = ServeAsync(client);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or SocketException)
        {
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            var stream = client.GetStream();
            var command = new byte[3];
            try
            {
                while (await stream.ReadAtLeastAsync(command, 3, throwOnEndOfStream: false, _stop.Token) == 3)
                    if (command[0] == 0x10 && command[1] == 0x04 && command[2] is >= 1 and <= 4)
                        await stream.WriteAsync(new[] { _answers[command[2] - 1] }, _stop.Token);
            }
            catch (Exception e) when (e is IOException or OperationCanceledException)
            {
            }
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
    }
}

/// <summary>Bağlantıyı kabul edip hiç cevap vermeyen port (ör. başka bir cihazın servisi).</summary>
internal sealed class SilentListener : IDisposable
{
    private readonly TcpListener _listener;

    public SilentListener(IPAddress address)
    {
        _listener = new TcpListener(address, 0);
        _listener.Start();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public void Dispose() => _listener.Stop();
}

/// <summary>Xprinter ağ kartının web sunucusu taklidi: başlıksız (HTTP/0.9) cevap verir.</summary>
internal sealed class XprinterWeb : IDisposable
{
    public const string ConfigPage = """
        <HTML><HEAD><TITLE>TCP/IP</TITLE></HEAD><BODY>
        <FORM action="/ip_config.htm" method="get">
        <INPUT onclick=onRadioClick() type=radio         value=1 name=dhcp_mode>
        <INPUT class=num disabled maxLength=2 size=16 value=90 name=DHCP_time>
        <INPUT onclick=onRadioClick() type=radio CHECKED value=0 name=dhcp_mode>
        <INPUT class=num maxLength=3 size=3 value=192 name=IP_1> .
        <INPUT class=num maxLength=3 size=3 value=168 name=IP_2> .
        <INPUT class=num maxLength=3 size=3 value=1   name=IP_3> .
        <INPUT class=num maxLength=3 size=3 value=103 name=IP_4>
        <INPUT class=num maxLength=3 size=3 value=255 name=MASK_1> .
        <INPUT class=num maxLength=3 size=3 value=255 name=MASK_2> .
        <INPUT class=num maxLength=3 size=3 value=255 name=MASK_3> .
        <INPUT class=num maxLength=3 size=3 value=0   name=MASK_4>
        <INPUT class=num maxLength=3 size=3 value=192 name=GW_IP_1> .
        <INPUT class=num maxLength=3 size=3 value=168 name=GW_IP_2> .
        <INPUT class=num maxLength=3 size=3 value=1   name=GW_IP_3> .
        <INPUT class=num maxLength=3 size=3 value=1   name=GW_IP_4>
        <INPUT type=hidden value=0 name=__use_dhcp>
        <INPUT onclick="return onSaveClick()" type=submit value=" Save " name=save>
        </FORM></BODY></HTML>
        """;

    private const string InfoPage = "<TD>Mac Address</TD><TD>00-61-68-B9-40-40</TD><TD>IP Address</TD><TD>192.168.1.103</TD>";

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentQueue<string> _requests = new();

    public XprinterWeb()
    {
        _listener.Start();
        _ = AcceptLoopAsync();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public IReadOnlyList<string> Requests => _requests.ToList();

    private async Task AcceptLoopAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                using var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                var stream = client.GetStream();
                var buffer = new byte[2048];
                var read = await stream.ReadAsync(buffer, _stop.Token);
                var path = Encoding.ASCII.GetString(buffer, 0, read).Split(' ')[1];
                _requests.Enqueue(path);

                var body = path.StartsWith("/ip_info.htm") ? InfoPage
                    : path.StartsWith("/ip_config.htm") ? ConfigPage
                    : "<HTML>OK</HTML>";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(body), _stop.Token);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or SocketException)
        {
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
    }
}
