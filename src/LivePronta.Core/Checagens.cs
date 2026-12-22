using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace LivePronta.Core;

public enum Gravidade { Ok, Aviso, Impede }

public sealed record Checagem(string Item, Gravidade Gravidade, string Mensagem);

/// <summary>Retrato do PC na hora de configurar. Bateria null = computador sem bateria (desktop).</summary>
public sealed record SituacaoPc(
    bool? NaTomada,
    InfoRede Rede,
    IReadOnlyCollection<string> Processos,
    bool WindowsUpdateAtivo,
    bool ObsAberto);

/// <summary>
/// Checagens do Preparar Live, na versão 1 só como avisos (nada é fechado nem trocado).
/// A única que impede é o OBS aberto, porque o perfil só pode ser escrito com ele fechado.
/// </summary>
public static class RegrasChecagens
{
    /// <summary>Programas que disputam a internet quando estão baixando.</summary>
    public static readonly IReadOnlyDictionary<string, string> Downloads = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["steam"] = "Steam", ["EpicGamesLauncher"] = "Epic Games", ["Battle.net"] = "Battle.net", ["EADesktop"] = "EA app",
        ["GalaxyClient"] = "GOG Galaxy", ["qbittorrent"] = "qBittorrent", ["utorrent"] = "uTorrent", ["BitTorrent"] = "BitTorrent",
    };

    /// <summary>Sincronização de arquivos: manda dados para a internet a qualquer momento.</summary>
    public static readonly IReadOnlyDictionary<string, string> Sincronizacao = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["OneDrive"] = "OneDrive", ["GoogleDriveFS"] = "Google Drive", ["Dropbox"] = "Dropbox",
    };

    public static IReadOnlyList<Checagem> Avaliar(SituacaoPc s)
    {
        var lista = new List<Checagem>();

        lista.Add(s.ObsAberto
            ? new("OBS", Gravidade.Impede, "O OBS está aberto. Feche o OBS (Arquivo > Sair) para o programa poder configurar.")
            : new("OBS", Gravidade.Ok, "OBS fechado"));

        if (s.NaTomada == false) lista.Add(new("Energia", Gravidade.Aviso, "Notebook na bateria: ligue na tomada antes da live."));
        else if (s.NaTomada == true) lista.Add(new("Energia", Gravidade.Ok, "Notebook na tomada"));

        var r = s.Rede;
        if (r.Tipo == TipoConexao.WiFi)
        {
            if (r.BandaGHz is < 5.0) lista.Add(new("Wi-Fi", Gravidade.Aviso, "Wi-Fi em 2,4 GHz: troque para a rede de 5 GHz do roteador."));
            else if (r.SinalPorcento is < CalculadoraVeredito.SinalWiFiMinimo) lista.Add(new("Wi-Fi", Gravidade.Aviso, $"Sinal do Wi-Fi fraco ({r.SinalPorcento}%): aproxime o PC do roteador."));
            else lista.Add(new("Wi-Fi", Gravidade.Ok, string.Create(Formato.PtBr, $"Wi-Fi em {r.BandaGHz:0.#} GHz, sinal {r.SinalPorcento}%")));
        }
        else if (r.Tipo == TipoConexao.Cabo) lista.Add(new("Conexão", Gravidade.Ok, "Cabo de rede"));
        else lista.Add(new("Conexão", Gravidade.Aviso, "Não achei conexão com a internet."));

        var abertos = s.Processos.Where(Downloads.ContainsKey).Select(p => Downloads[p]).Distinct().ToList();
        lista.Add(abertos.Count > 0
            ? new("Downloads", Gravidade.Aviso, $"Abertos: {string.Join(", ", abertos)}. Se estiverem baixando algo, pause ou feche antes da live.")
            : new("Downloads", Gravidade.Ok, "Nenhum programa de download aberto"));

        var sync = s.Processos.Where(Sincronizacao.ContainsKey).Select(p => Sincronizacao[p]).Distinct().ToList();
        if (sync.Count > 0)
            lista.Add(new("Sincronização", Gravidade.Aviso, $"{string.Join(", ", sync)} aberto: pause a sincronização durante a live para não disputar o upload."));

        if (s.WindowsUpdateAtivo)
            lista.Add(new("Windows Update", Gravidade.Ok, "Windows Update ativo (normal; se baixar algo grande, a internet sente)"));

        return lista;
    }
}

/// <summary>Lê a situação do PC (só leitura).</summary>
[SupportedOSPlatform("windows")]
public static class LeitorSituacao
{
    public static SituacaoPc Ler(InfoRede rede)
    {
        var nomes = Process.GetProcesses().Select(p => { try { return p.ProcessName; } catch { return ""; } })
            .Where(n => n.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return new SituacaoPc(NaTomada(), rede, nomes, ServicoRodando("wuauserv"), nomes.Contains("obs64") || nomes.Contains("obs32"));
    }

    private static bool? NaTomada()
    {
        if (!GetSystemPowerStatus(out var s)) return null;
        if ((s.BatteryFlag & 128) != 0) return null;   // 128 = sem bateria (desktop)
        return s.ACLineStatus switch { 1 => true, 0 => false, _ => null };
    }

    private static bool ServicoRodando(string nome)
    {
        var scm = OpenSCManager(null, null, 0x0001);   // SC_MANAGER_CONNECT
        if (scm == IntPtr.Zero) return false;
        try
        {
            var svc = OpenService(scm, nome, 0x0004);   // SERVICE_QUERY_STATUS
            if (svc == IntPtr.Zero) return false;
            try { return QueryServiceStatus(svc, out var st) && st.CurrentState == 4; }   // 4 = executando
            finally { CloseServiceHandle(svc); }
        }
        finally { CloseServiceHandle(scm); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }
    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatus { public int ServiceType, CurrentState, ControlsAccepted, Win32ExitCode, ServiceSpecificExitCode, CheckPoint, WaitHint; }

    [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out SystemPowerStatus s);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr OpenSCManager(string? maquina, string? banco, int acesso);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr OpenService(IntPtr scm, string nome, int acesso);
    [DllImport("advapi32.dll")] private static extern bool QueryServiceStatus(IntPtr svc, out ServiceStatus st);
    [DllImport("advapi32.dll")] private static extern bool CloseServiceHandle(IntPtr h);
}
