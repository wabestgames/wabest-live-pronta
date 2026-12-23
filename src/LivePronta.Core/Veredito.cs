using System.Globalization;

namespace LivePronta.Core;

public enum Situacao { Ok, Atencao, AbaixoDoMinimo }

public sealed record ItemVerificado(string Item, string Encontrado, string Minimo, Situacao Situacao, string? Observacao = null);

public sealed record Qualidade(int Altura, int Qps, int Kbps)
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
    public override string ToString() => $"{Altura}p {Qps} qps, {Kbps.ToString("N0", PtBr)} kbps";
}

/// <summary>Sugestão para transmitir em N plataformas ao mesmo tempo.</summary>
public sealed record SugestaoPlataformas(int Plataformas, Qualidade? Qualidade, bool DentroDoRecomendado);

public sealed record Veredito(
    bool AtendeMinimo,
    bool PcForte,
    int MaxPlataformas,
    IReadOnlyList<ItemVerificado> Itens,
    IReadOnlyList<SugestaoPlataformas> Sugestoes,
    string Resumo);

/// <summary>
/// Regras da seção "Configuração mínima e faixas de qualidade" do plano.
/// Os números são ponto de partida e serão calibrados na fase de testes.
/// </summary>
public static class CalculadoraVeredito
{
    public const int NucleosMinimo = 4, NucleosForte = 6;
    public const double MemoriaMinimaGB = 8, MemoriaForteGB = 16;
    public const double UploadMinimoMbps = 5;
    public const int SinalWiFiMinimo = 70;
    public static readonly Version ObsMinimo = new(30, 0);

    public static readonly Qualidade Q1080p60 = new(1080, 60, 6000);
    public static readonly Qualidade Q1080p30 = new(1080, 30, 6000);
    public static readonly Qualidade Q720p30Alta = new(720, 30, 3500);
    public static readonly Qualidade Q720p30 = new(720, 30, 3000);

    /// <summary>Upload necessário (Mbps) para 1080p 60 em PC forte, com 1, 2 ou 3 plataformas.</summary>
    private static readonly double[] Upload1080p60 = [9, 18, 25];

    public static Veredito Calcular(Diagnostico d)
    {
        var itens = new List<ItemVerificado>
        {
            VerificarSistema(d.Sistema),
            VerificarProcessador(d.Processador),
            VerificarMemoria(d.MemoriaGB),
            VerificarCodificador(d.MelhorPlaca, d.Placas),
            VerificarObs(d.Obs),
            VerificarUpload(d.UploadMbps),
            VerificarConexao(d.Rede),
        };

        var atende = itens.All(i => i.Situacao != Situacao.AbaixoDoMinimo);
        var forte = d.MelhorPlaca?.Nivel == NivelCodificador.Forte
                    && d.Processador.Nucleos >= NucleosForte
                    && d.MemoriaGB >= MemoriaForteGB;

        var max = d.UploadMbps is { } up ? MaxPlataformas(up) : 0;
        var sugestoes = d.UploadMbps is { } u && atende
            ? Enumerable.Range(1, 3).Select(k => Sugerir(k, u, max, forte)).ToList()
            : [];

        return new Veredito(atende, forte, max, itens, sugestoes, Resumir(atende, d.UploadMbps, max, sugestoes));
    }

    public static int MaxPlataformas(double uploadMbps) => uploadMbps switch
    {
        >= 15 => 3,
        >= 10 => 2,
        >= 5 => 1,
        _ => 0,
    };

    public static Qualidade? QualidadeDaFaixa(double uploadMbps) => uploadMbps switch
    {
        >= 25 => Q1080p30,
        >= 10 => Q720p30Alta,
        >= 5 => Q720p30,
        _ => null,
    };

    public static SugestaoPlataformas Sugerir(int plataformas, double uploadMbps, int max, bool pcForte)
    {
        if (plataformas > max) return new SugestaoPlataformas(plataformas, null, false);
        var qualidade = pcForte && uploadMbps >= Upload1080p60[plataformas - 1]
            ? Q1080p60
            : QualidadeDaFaixa(uploadMbps);
        return new SugestaoPlataformas(plataformas, qualidade, true);
    }

    private static string Resumir(bool atende, double? upload, int max, List<SugestaoPlataformas> sugestoes)
    {
        if (!atende)
            return "Este PC está abaixo da configuração mínima. O programa não configuraria o OBS: veja acima o que falta.";
        if (upload is null)
            return "O PC atende ao mínimo, mas o upload não foi medido. Sem ele não dá para dizer quantas plataformas cabem.";
        var melhor = sugestoes.Last(s => s.DentroDoRecomendado);
        var plural = max == 1 ? "1 plataforma" : $"até {max} plataformas ao mesmo tempo";
        return $"Este PC e esta internet aguentam {plural}, em {melhor.Qualidade}.";
    }

    private static ItemVerificado VerificarSistema(InfoSistema s)
    {
        var ok = s.Build >= 10240 && s.Is64Bits;
        var obs = ok && s.Build < 22000 ? "O recomendado é o Windows 11 atualizado." : null;
        return new("Sistema", $"{s.Nome} {s.Versao} ({(s.Is64Bits ? "64" : "32")} bits)", "Windows 10 ou 11, 64 bits",
            ok ? Situacao.Ok : Situacao.AbaixoDoMinimo, obs);
    }

    private static ItemVerificado VerificarProcessador(InfoProcessador p) =>
        new("Processador", $"{p.Nome} ({p.Nucleos} núcleos, {p.Threads} threads)", $"{NucleosMinimo} núcleos",
            p.Nucleos >= NucleosMinimo ? Situacao.Ok : Situacao.AbaixoDoMinimo);

    private static ItemVerificado VerificarMemoria(double gb) =>
        new("Memória", string.Create(Formato.PtBr, $"{gb:0.#} GB"), $"{MemoriaMinimaGB:0} GB",
            gb >= MemoriaMinimaGB ? Situacao.Ok : Situacao.AbaixoDoMinimo);

    private static ItemVerificado VerificarCodificador(InfoPlacaVideo? p, IReadOnlyList<InfoPlacaVideo> todas)
    {
        const string minimo = "NVIDIA GTX 1650+, Intel 7ª geração+ ou AMD RX 400+";
        if (p is null)
            return new("Codificador de vídeo", "nenhuma placa de vídeo encontrada", minimo, Situacao.AbaixoDoMinimo);
        var ok = p.Nivel >= NivelCodificador.Minimo;
        return new("Codificador de vídeo", $"{p.Codificador} — {p.Nome}", minimo,
            ok ? Situacao.Ok : Situacao.AbaixoDoMinimo,
            ok ? "Deduzido pelo nome da placa; a versão final confirma pelo OBS." + OutrasPlacas(p, todas) : null);
    }

    /// <summary>Notebook com duas placas: diz que a outra foi vista e por que não é ela que codifica a live.</summary>
    private static string OutrasPlacas(InfoPlacaVideo escolhida, IReadOnlyList<InfoPlacaVideo> todas)
    {
        var outras = todas.Where(o => o != escolhida && o.Fabricante != Fabricante.Desconhecido).ToList();
        if (outras.Count == 0) return "";
        var antiga = outras.Any(o => o.Nivel < NivelCodificador.Minimo);
        return $" Também encontrada: {string.Join(", ", outras.Select(o => o.Nome).Distinct())}. A live é codificada pela {escolhida.Nome}"
            + (antiga ? ", porque o codificador da outra é antigo ou não foi confirmado" : "")
            + "; a outra fica livre para o jogo.";
    }

    private static ItemVerificado VerificarObs(InfoObs o)
    {
        if (!o.Instalado)
            return new("OBS Studio", "não encontrado", "versão 30 ou superior", Situacao.AbaixoDoMinimo,
                "Instale o OBS Studio pelo site oficial (obsproject.com).");
        var ok = o.Versao is not null && o.Versao >= ObsMinimo;
        return new("OBS Studio", o.Versao?.ToString() ?? "versão desconhecida", "versão 30 ou superior",
            ok ? Situacao.Ok : Situacao.AbaixoDoMinimo, ok ? null : "Atualize o OBS Studio.");
    }

    private static ItemVerificado VerificarUpload(double? mbps)
    {
        if (mbps is null)
            return new("Upload", "não medido", $"{UploadMinimoMbps:0} Mbps", Situacao.Atencao);
        return new("Upload", string.Create(Formato.PtBr, $"{mbps:0.0} Mbps (aproximado)"), $"{UploadMinimoMbps:0} Mbps",
            mbps >= UploadMinimoMbps ? Situacao.Ok : Situacao.AbaixoDoMinimo,
            mbps >= UploadMinimoMbps ? null : "Abaixo de 5 Mbps a live trava. Tente o cabo de rede ou um plano com mais upload.");
    }

    private static ItemVerificado VerificarConexao(InfoRede r)
    {
        const string minimo = "Wi-Fi 5 GHz com sinal forte (cabo recomendado)";
        switch (r.Tipo)
        {
            case TipoConexao.Cabo:
                return new("Conexão", $"cabo de rede ({r.NomeAdaptador})", minimo, Situacao.Ok);
            case TipoConexao.WiFi:
                var banda = r.BandaGHz is { } b ? string.Create(Formato.PtBr, $"{b:0.#} GHz") : "banda desconhecida";
                var sinal = r.SinalPorcento is { } s ? $"sinal {s}%" : "sinal desconhecido";
                var texto = $"Wi-Fi, {banda}, {sinal}";
                if (r.BandaGHz is null || r.SinalPorcento is null)
                    return new("Conexão", texto, minimo, Situacao.Atencao, "Não foi possível ler a banda ou o sinal do Wi-Fi.");
                if (r.BandaGHz < 5)
                    return new("Conexão", texto, minimo, Situacao.AbaixoDoMinimo,
                        "Conecte na rede de 5 GHz do roteador ou use cabo de rede.");
                if (r.SinalPorcento < SinalWiFiMinimo)
                    return new("Conexão", texto, minimo, Situacao.AbaixoDoMinimo,
                        $"Sinal abaixo de {SinalWiFiMinimo}%: aproxime o PC do roteador ou use cabo de rede.");
                return new("Conexão", texto, minimo, Situacao.Ok, "Atende ao mínimo; o cabo de rede é mais estável.");
            default:
                return new("Conexão", "não identificada", minimo, Situacao.Atencao);
        }
    }
}
