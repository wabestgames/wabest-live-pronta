using System.Text.RegularExpressions;

namespace LivePronta.Core;

/// <summary>
/// Deduz o codificador de vídeo pelo nome da placa, conforme a configuração mínima do plano:
/// NVIDIA GTX 1650 ou superior (NVENC), Intel a partir da 7ª geração (Quick Sync), AMD RX 400 ou superior (AMF).
/// "Forte" = NVIDIA RTX ou Intel Arc. Na versão final, o OBS confirma os codificadores de verdade.
/// </summary>
public static partial class ClassificadorPlacaVideo
{
    public static InfoPlacaVideo Classificar(string nome, string? versaoDriver = null)
    {
        // Tira (R) e (TM), que o Windows põe no meio dos nomes ("Iris(R) Xe"), e junta espaços repetidos.
        var n = Espacos().Replace(Marcas().Replace(nome.ToUpperInvariant(), " "), " ").Trim();
        var (fabricante, codificador, nivel) = Deduzir(n);
        var av1 = nivel >= NivelCodificador.Minimo && TemAv1(n);
        return new InfoPlacaVideo(nome.Trim(), versaoDriver, fabricante, codificador, nivel, av1);
    }

    /// <summary>
    /// Placas que codificam AV1: Intel Arc (inclusive a integrada dos Core Ultra), NVIDIA RTX 40/50,
    /// AMD RX 7000/9000 e os integrados Radeon 780M/880M/890M. O OBS confirma na versão final.
    /// </summary>
    private static bool TemAv1(string n) =>
        (n.Contains("INTEL") && n.Contains("ARC"))
        || RtxAv1().IsMatch(n)
        || (AmdRx().Match(n) is { Success: true } rx && rx.Groups[1].Value.Length == 4 && rx.Groups[1].Value[0] is '7' or '9')
        || AmdApuAv1().IsMatch(n);

    private static (Fabricante, string, NivelCodificador) Deduzir(string n)
    {
        if (n.Contains("MICROSOFT BASIC") || n.Contains("VIRTUAL") || n.Contains("REMOTE") || n.Contains("PARSEC"))
            return (Fabricante.Desconhecido, "nenhum (adaptador virtual)", NivelCodificador.Nenhum);

        if (n.Contains("NVIDIA") || n.Contains("GEFORCE") || n.Contains("QUADRO"))
        {
            if (Rtx().IsMatch(n)) return (Fabricante.Nvidia, "NVENC", NivelCodificador.Forte);
            if (Gtx16().IsMatch(n)) return (Fabricante.Nvidia, "NVENC", NivelCodificador.Minimo);
            if (Mx().IsMatch(n)) return (Fabricante.Nvidia, "nenhum (a série MX não tem NVENC)", NivelCodificador.Nenhum);
            if (n.Contains("GTX")) return (Fabricante.Nvidia, "NVENC de geração antiga", NivelCodificador.AbaixoDoMinimo);
            return (Fabricante.Nvidia, "NVENC não confirmado", NivelCodificador.AbaixoDoMinimo);
        }

        if (n.Contains("INTEL"))
        {
            if (n.Contains("ARC")) return (Fabricante.Intel, "Quick Sync (Intel Arc)", NivelCodificador.Forte);
            if (n.Contains("IRIS XE") || n.Contains("IRIS PLUS") || n.Contains("UHD") || IntelHd6xx().IsMatch(n))
                return (Fabricante.Intel, "Quick Sync", NivelCodificador.Minimo);
            return (Fabricante.Intel, "Quick Sync de geração antiga ou não confirmado", NivelCodificador.AbaixoDoMinimo);
        }

        if (n.Contains("AMD") || n.Contains("RADEON"))
        {
            var rx = AmdRx().Match(n);
            if (rx.Success)
                return int.Parse(rx.Groups[1].Value) >= 400
                    ? (Fabricante.Amd, "AMF", NivelCodificador.Minimo)
                    : (Fabricante.Amd, "AMF de geração antiga", NivelCodificador.AbaixoDoMinimo);
            // Gráficos integrados dos Ryzen (Vega, 680M, 780M, "Radeon Graphics") têm codificador VCN.
            if (n.Contains("VEGA") || n.Contains("RADEON GRAPHICS") || AmdApu().IsMatch(n))
                return (Fabricante.Amd, "AMF", NivelCodificador.Minimo);
            return (Fabricante.Amd, "AMF de geração antiga ou não confirmado", NivelCodificador.AbaixoDoMinimo);
        }

        return (Fabricante.Desconhecido, "não identificado", NivelCodificador.Nenhum);
    }

    [GeneratedRegex(@"\((R|TM)\)")] private static partial Regex Marcas();
    [GeneratedRegex(@"\s+")] private static partial Regex Espacos();
    [GeneratedRegex(@"\bRTX\b")] private static partial Regex Rtx();
    // Sem \b no fim: nomes como "GTX 1660Ti" e "RX 6600M" grudam letras no número.
    [GeneratedRegex(@"\bGTX\s*16\d\d")] private static partial Regex Gtx16();
    [GeneratedRegex(@"\bMX\s*\d{3}")] private static partial Regex Mx();
    [GeneratedRegex(@"\bHD GRAPHICS\s*6\d\d")] private static partial Regex IntelHd6xx();
    [GeneratedRegex(@"\bRX\s*(\d{3,4})")] private static partial Regex AmdRx();
    [GeneratedRegex(@"\b[6-9]\d0M\b")] private static partial Regex AmdApu();
    [GeneratedRegex(@"\bRTX\s*(A\d+\s*)?[45]0\d0")] private static partial Regex RtxAv1();
    [GeneratedRegex(@"\b(7[89]0M|8[89]0M)\b")] private static partial Regex AmdApuAv1();
}
