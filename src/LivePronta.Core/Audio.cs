using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace LivePronta.Core;

public enum TipoAudio { Saida, Entrada }

/// <summary>Um dispositivo de áudio ativo. Id no formato do Windows e do OBS: "{0.0.0.00000000}.{guid}".</summary>
public sealed record DispositivoAudio(TipoAudio Tipo, string Nome, string Interface, string Id)
{
    public string NomeCompleto => string.IsNullOrWhiteSpace(Interface) ? Nome : $"{Nome} ({Interface})";
}

/// <summary>Uma opção da pergunta "qual áudio vai usar na live?".</summary>
public sealed record OpcaoAudio(string Nome, DispositivoAudio Saida, DispositivoAudio? Entrada, bool AudioDoComputador)
{
    public bool TemMicrofone => Entrada is not null;
}

/// <summary>
/// Regras do Preparar Live, sem os nomes fixos do notebook do canal:
/// - headset = saída ativa que tem um microfone ativo na MESMA interface (o mesmo aparelho);
/// - ficam de fora os dispositivos virtuais (Voicemeeter, VB-Audio, Steam), o áudio de monitores (HDMI/DisplayPort)
///   e o áudio da própria placa-mãe, que vira a opção "Áudio do computador";
/// - "Áudio do computador" = a saída e a entrada padrão do Windows que não são de um headset, sempre por último.
/// </summary>
public static partial class ClassificadorAudio
{
    public static IReadOnlyList<OpcaoAudio> Opcoes(IReadOnlyList<DispositivoAudio> ativos, string? idSaidaPadrao, string? idEntradaPadrao)
    {
        var lista = new List<OpcaoAudio>();
        foreach (var s in ativos.Where(d => d.Tipo == TipoAudio.Saida && !Ignorar(d) && !DoComputador(d)))
        {
            var mic = ativos.FirstOrDefault(d => d.Tipo == TipoAudio.Entrada && !Ignorar(d)
                && string.Equals(d.Interface.Trim(), s.Interface.Trim(), StringComparison.OrdinalIgnoreCase));
            if (mic is not null || FoneSemMicrofone().IsMatch(s.NomeCompleto))
                lista.Add(new OpcaoAudio(string.IsNullOrWhiteSpace(s.Interface) ? s.Nome : s.Interface.Trim(), s, mic, false));
        }

        var dosHeadsets = lista.SelectMany(o => new[] { o.Saida.Id, o.Entrada?.Id }).ToHashSet();
        var saidaPc = ativos.FirstOrDefault(d => d.Id == idSaidaPadrao && !dosHeadsets.Contains(d.Id) && !Ignorar(d))
                      ?? ativos.FirstOrDefault(d => d.Tipo == TipoAudio.Saida && DoComputador(d));
        var entradaPc = ativos.FirstOrDefault(d => d.Id == idEntradaPadrao && !dosHeadsets.Contains(d.Id) && !Ignorar(d))
                        ?? ativos.FirstOrDefault(d => d.Tipo == TipoAudio.Entrada && DoComputador(d));
        if (saidaPc is not null)
            lista.Add(new OpcaoAudio("Áudio do computador", saidaPc, entradaPc, true));
        return lista;
    }

    /// <summary>Virtuais e áudio de monitor: nunca aparecem como opção.</summary>
    public static bool Ignorar(DispositivoAudio d) => Virtual().IsMatch(d.NomeCompleto);

    /// <summary>Áudio da placa-mãe ou do notebook (alto-falantes e microfones embutidos).</summary>
    public static bool DoComputador(DispositivoAudio d) => Embutido().IsMatch(d.NomeCompleto);

    [GeneratedRegex(@"Voicemeeter|VB-Audio|CABLE (Input|Output)|Steam Streaming|Display Audio|NVIDIA High Definition|AMD High Definition|HDMI|DisplayPort|Virtual", RegexOptions.IgnoreCase)]
    private static partial Regex Virtual();
    [GeneratedRegex(@"Realtek|Smart Sound|microfones digitais|Digital Microphones|Conexant|Cirrus Logic|SoundWire|High Definition Audio Device|Synaptics|ESS Audio", RegexOptions.IgnoreCase)]
    private static partial Regex Embutido();
    [GeneratedRegex(@"Fone|Headphone|Headset|Auricular", RegexOptions.IgnoreCase)]
    private static partial Regex FoneSemMicrofone();
}

/// <summary>Lê os dispositivos de áudio ativos no registro do Windows (só leitura, sem administrador).</summary>
[SupportedOSPlatform("windows")]
public static class LeitorAudio
{
    private const string Raiz = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio";
    private const string PropNome = "{a45c254e-df1c-4efd-8020-67d146a850e0},2";
    private const string PropInterface = "{b3f8fa53-0004-438e-9003-51a46e139bfc},6";

    public static IReadOnlyList<DispositivoAudio> ListarAtivos()
    {
        var lista = new List<DispositivoAudio>();
        foreach (var (pasta, tipo, prefixo) in new[] { ("Render", TipoAudio.Saida, "{0.0.0.00000000}"), ("Capture", TipoAudio.Entrada, "{0.0.1.00000000}") })
        {
            using var chave = Registry.LocalMachine.OpenSubKey($@"{Raiz}\{pasta}");
            if (chave is null) continue;
            foreach (var guid in chave.GetSubKeyNames())
            {
                using var disp = chave.OpenSubKey(guid);
                if (disp?.GetValue("DeviceState") is not int estado || estado != 1) continue;   // 1 = ativo
                using var props = disp.OpenSubKey("Properties");
                var nome = props?.GetValue(PropNome) as string ?? "Dispositivo de áudio";
                var intf = props?.GetValue(PropInterface) as string ?? "";
                lista.Add(new DispositivoAudio(tipo, nome, intf, $"{prefixo}.{guid}"));
            }
        }
        return lista;
    }
}
