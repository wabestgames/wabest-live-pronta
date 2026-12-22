using System.Diagnostics;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace LivePronta.Core;

/// <summary>
/// Lê o computador sem alterar nada: só consultas ao Windows (WMI, registro, netsh) e à pasta do OBS.
/// </summary>
[SupportedOSPlatform("windows")]
public static partial class LeitorComputador
{
    public static InfoSistema LerSistema()
    {
        using var chave = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        var build = int.TryParse(chave?.GetValue("CurrentBuildNumber") as string, out var b) ? b : Environment.OSVersion.Version.Build;
        var edicao = chave?.GetValue("EditionID") as string;
        var versao = chave?.GetValue("DisplayVersion") as string ?? "";
        // O registro diz "Windows 10" mesmo no 11; o número do build é o que separa os dois.
        var nome = (build >= 22000 ? "Windows 11" : "Windows 10") + (edicao is null ? "" : $" {edicao}");
        return new InfoSistema(nome, versao, build, Environment.Is64BitOperatingSystem);
    }

    public static InfoProcessador LerProcessador()
    {
        string nome = "desconhecido";
        int nucleos = 0, threads = 0;
        foreach (var cpu in Consultar("SELECT Name, NumberOfCores, NumberOfLogicalProcessors FROM Win32_Processor"))
        {
            nome = (cpu["Name"] as string)?.Trim() ?? nome;
            nucleos += Convert.ToInt32(cpu["NumberOfCores"] ?? 0);
            threads += Convert.ToInt32(cpu["NumberOfLogicalProcessors"] ?? 0);
        }
        if (threads == 0) threads = Environment.ProcessorCount;
        return new InfoProcessador(nome, nucleos, threads);
    }

    /// <summary>Memória instalada nos pentes, em GB (não a "utilizável", que desconta o vídeo integrado).</summary>
    public static double LerMemoriaGB()
    {
        ulong total = 0;
        foreach (var pente in Consultar("SELECT Capacity FROM Win32_PhysicalMemory"))
            total += Convert.ToUInt64(pente["Capacity"] ?? 0UL);
        if (total == 0)
            foreach (var cs in Consultar("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem"))
                total = Convert.ToUInt64(cs["TotalPhysicalMemory"] ?? 0UL);
        return Math.Round(total / 1024d / 1024d / 1024d, 1);
    }

    public static IReadOnlyList<InfoPlacaVideo> LerPlacasVideo() =>
        Consultar("SELECT Name, DriverVersion FROM Win32_VideoController")
            .Select(p => ClassificadorPlacaVideo.Classificar(p["Name"] as string ?? "desconhecida", p["DriverVersion"] as string))
            .ToList();

    public static InfoObs LerObs()
    {
        var pastas = new List<string>();
        foreach (var vista in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using var raiz = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, vista);
            using var chave = raiz.OpenSubKey(@"SOFTWARE\OBS Studio");
            if (chave?.GetValue(null) is string pasta && pasta.Length > 0) pastas.Add(pasta);
        }
        pastas.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "obs-studio"));

        foreach (var pasta in pastas.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var exe = Path.Combine(pasta, "bin", "64bit", "obs64.exe");
            if (!File.Exists(exe)) continue;
            var info = FileVersionInfo.GetVersionInfo(exe);
            var texto = VersaoNumerica().Match(info.ProductVersion ?? info.FileVersion ?? "").Value;
            return new InfoObs(true, Version.TryParse(texto, out var v) ? v : null, pasta);
        }
        return new InfoObs(false, null, null);
    }

    /// <summary>Página oficial do plugin que manda a live para mais de uma plataforma.</summary>
    public const string PaginaPluginMultiRtmp = "https://github.com/sorayuki/obs-multi-rtmp/releases/latest";

    /// <summary>O plugin obs-multi-rtmp está instalado? Sem ele, o OBS ignora as plataformas adicionais sem avisar.</summary>
    public static bool TemPluginMultiRtmp(string? pastaObs, string? programData = null)
    {
        programData ??= Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var lugares = new List<string> { Path.Combine(programData, "obs-studio", "plugins", "obs-multi-rtmp", "bin", "64bit", "obs-multi-rtmp.dll") };
        if (pastaObs is not null) lugares.Add(Path.Combine(pastaObs, "obs-plugins", "64bit", "obs-multi-rtmp.dll"));
        return lugares.Any(File.Exists);
    }

    public static InfoRede LerRede()
    {
        var ativos = NetworkInterface.GetAllNetworkInterfaces()
            .Where(i => i.OperationalStatus == OperationalStatus.Up
                        && i.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                        && !EhVirtual(i.Description)
                        && i.GetIPProperties().GatewayAddresses.Any(g => !g.Address.Equals(System.Net.IPAddress.Any)))
            .ToList();

        // Com cabo e Wi-Fi ligados ao mesmo tempo, o Windows prefere o cabo.
        var cabo = ativos.FirstOrDefault(i => i.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet);
        if (cabo is not null) return new InfoRede(TipoConexao.Cabo, cabo.Description, null, null);

        var wifi = ativos.FirstOrDefault(i => i.NetworkInterfaceType == NetworkInterfaceType.Wireless80211);
        if (wifi is not null)
        {
            var (banda, sinal) = LerWiFi(RodarNetsh());
            return new InfoRede(TipoConexao.WiFi, wifi.Description, banda, sinal);
        }
        return new InfoRede(TipoConexao.Desconhecida, null, null, null);
    }

    /// <summary>Extrai banda e sinal da saída de "netsh wlan show interfaces" (português ou inglês).</summary>
    internal static (double? BandaGHz, int? SinalPorcento) LerWiFi(string saida)
    {
        int? sinal = SinalWiFi().Match(saida) is { Success: true } s ? int.Parse(s.Groups[1].Value) : null;
        double? banda = BandaWiFi().Match(saida) is { Success: true } b
            ? double.Parse(b.Groups[1].Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture)
            : null;
        if (banda is null && CanalWiFi().Match(saida) is { Success: true } c)
            banda = int.Parse(c.Groups[1].Value) <= 14 ? 2.4 : 5; // canais 1–14 são 2,4 GHz
        return (banda, sinal);
    }

    private static string RodarNetsh()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("netsh", "wlan show interfaces")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            if (p is null) return "";
            var saida = p.StandardOutput.ReadToEnd();
            p.WaitForExit(5000);
            return saida;
        }
        catch { return ""; }
    }

    private static bool EhVirtual(string descricao)
    {
        var d = descricao.ToUpperInvariant();
        return d.Contains("VIRTUAL") || d.Contains("HYPER-V") || d.Contains("VPN") || d.Contains("TAP-")
               || d.Contains("WIREGUARD") || d.Contains("LOOPBACK") || d.Contains("BLUETOOTH");
    }

    private static List<ManagementBaseObject> Consultar(string wql)
    {
        try
        {
            using var busca = new ManagementObjectSearcher(wql);
            return busca.Get().Cast<ManagementBaseObject>().ToList();
        }
        catch (ManagementException) { return []; }
    }

    [GeneratedRegex(@"\d+(\.\d+){1,3}")] private static partial Regex VersaoNumerica();
    [GeneratedRegex(@"^\s*(?:Sinal|Signal)\s*:\s*(\d+)\s*%", RegexOptions.Multiline | RegexOptions.IgnoreCase)] private static partial Regex SinalWiFi();
    [GeneratedRegex(@"^\s*(?:Banda|Band)\s*:\s*([\d.,]+)\s*GHz", RegexOptions.Multiline | RegexOptions.IgnoreCase)] private static partial Regex BandaWiFi();
    [GeneratedRegex(@"^\s*(?:Canal|Channel)\s*:\s*(\d+)", RegexOptions.Multiline | RegexOptions.IgnoreCase)] private static partial Regex CanalWiFi();
}
