namespace LivePronta.Core;

public enum Plataforma { YouTube, Twitch, Kick, Outra }

/// <summary>
/// Um destino da live. A chave nunca aparece em texto: o ToString a esconde.
/// PelaConta (só YouTube): a pessoa conecta a conta dentro do OBS e o próprio OBS cria, preenche a chave e encerra a live.
/// </summary>
public sealed record Destino(Plataforma Plataforma, string Chave, string? Servidor = null, string? Nome = null, bool PelaConta = false)
{
    public string NomeExibido => Plataforma == Plataforma.Outra ? (string.IsNullOrWhiteSpace(Nome) ? "Outra plataforma" : Nome!.Trim()) : Plataforma.ToString();
    public bool TemChave => PelaConta || !string.IsNullOrWhiteSpace(Chave);

    /// <summary>Servidor de cada plataforma. Kick e Outra usam o que a pessoa colou do painel da plataforma.</summary>
    public string? ServidorEfetivo => Plataforma switch
    {
        Plataforma.YouTube => "rtmps://a.rtmps.youtube.com:443/live2",
        Plataforma.Twitch => "rtmp://live.twitch.tv/app",
        _ => string.IsNullOrWhiteSpace(Servidor) ? null : Servidor.Trim(),
    };

    public override string ToString() => $"{NomeExibido} ({(PelaConta ? "conta conectada no OBS" : TemChave ? "chave colada" : "sem chave")})";
}

public enum TipoCodificador { Nvenc, QuickSync, Amf, X264 }

/// <summary>Uma codificação de vídeo: id do codificador no OBS e taxa em kbps.</summary>
public sealed record Codificacao(string IdObs, bool Av1, int Kbps);

/// <summary>O que vai ser escrito no OBS.</summary>
public sealed record PlanoLive(
    Destino Principal,
    IReadOnlyList<Destino> Adicionais,
    Codificacao CodificacaoPrincipal,
    Codificacao? CodificacaoCompartilhada,
    int Altura,
    int Qps,
    IReadOnlyList<string> Avisos)
{
    /// <summary>Quantas vezes o vídeo é codificado: 1 (todos compartilham) ou 2 (AV1 no YouTube + H.264 para as outras).</summary>
    public int Codificacoes => CodificacaoCompartilhada is null ? 1 : 2;
}

/// <summary>
/// Regras da seção "Regras herdadas do Preparar Live" do plano:
/// - Saída principal = YouTube; sem YouTube, a primeira marcada na ordem Twitch, Kick, Outra.
///   As demais vão pelo plugin obs-multi-rtmp; a principal não entra no plugin (não vai em dobro).
/// - Destino sem chave (ou sem servidor, na Kick e na Outra) fica de fora, com aviso.
/// - AV1 só no YouTube, só em PC forte com placa que codifica AV1. Nesse caso as outras plataformas vão
///   num H.264 compartilhado (2 codificações). Fora disso, um H.264 único para todos (1 codificação).
/// - Com uma plataforma só, a taxa sobe até o teto da plataforma se o upload tiver folga de 30%.
/// </summary>
public static class PlanejadorLive
{
    public const double Folga = 0.7;           // usa no máximo 70% do upload medido
    public const int TetoYouTube = 10000;      // igual ao setup do canal (AV1 só YouTube)
    public const int TetoOutras = 6000;        // Twitch aceita cerca de 6.000 kbps
    private static readonly Plataforma[] OrdemPrincipal = [Plataforma.YouTube, Plataforma.Twitch, Plataforma.Kick, Plataforma.Outra];

    public static PlanoLive Planejar(
        IReadOnlyList<Destino> escolhidos,
        Qualidade qualidade,
        InfoPlacaVideo? placa,
        bool pcForte,
        double? uploadMbps,
        Version? versaoObs)
    {
        var avisos = new List<string>();
        var validos = new List<Destino>();
        foreach (var d in escolhidos)
        {
            if (!d.TemChave) avisos.Add($"{d.NomeExibido}: falta colar a chave de transmissão. Ficou de fora desta live.");
            else if (d.ServidorEfetivo is null) avisos.Add($"{d.NomeExibido}: falta colar o servidor (URL) da plataforma. Ficou de fora desta live.");
            else validos.Add(d);
        }
        if (validos.Count == 0) throw new InvalidOperationException("Nenhuma plataforma com chave e servidor. Cole pelo menos uma chave.");

        var principal = OrdemPrincipal.Select(p => validos.FirstOrDefault(d => d.Plataforma == p)).First(d => d is not null)!;
        var adicionais = validos.Where(d => !ReferenceEquals(d, principal)).ToList();

        var tipo = TipoDe(placa);
        var av1 = principal.Plataforma == Plataforma.YouTube && pcForte && placa?.CodificaAv1 == true;

        var kbps = qualidade.Kbps;
        if (validos.Count == 1 && uploadMbps is { } up)
        {
            var teto = principal.Plataforma == Plataforma.YouTube && av1 ? TetoYouTube : TetoOutras;
            kbps = Math.Max(kbps, Math.Min(teto, (int)(up * 1000 * Folga / 500) * 500));
        }

        var codPrincipal = new Codificacao(IdCodificador(tipo, av1, versaoObs), av1, kbps);
        Codificacao? compartilhada = av1 && adicionais.Count > 0
            ? new Codificacao(IdCodificador(tipo, av1: false, versaoObs), false, qualidade.Kbps)
            : null;

        if (tipo == TipoCodificador.X264)
            avisos.Add("Nenhum codificador de placa de vídeo confirmado: o vídeo vai ser codificado pelo processador (x264), que pesa mais.");
        if (validos.Count > CalculadoraVeredito.MaxPlataformas(uploadMbps ?? double.MaxValue))
            avisos.Add("Mais plataformas do que o recomendado para este upload: risco de travar. O teste de 2 minutos vai mostrar.");

        return new PlanoLive(principal, adicionais, codPrincipal, compartilhada, qualidade.Altura, qualidade.Qps, avisos);
    }

    public static TipoCodificador TipoDe(InfoPlacaVideo? placa) =>
        placa is null || placa.Nivel < NivelCodificador.Minimo ? TipoCodificador.X264 : placa.Fabricante switch
        {
            Fabricante.Nvidia => TipoCodificador.Nvenc,
            Fabricante.Intel => TipoCodificador.QuickSync,
            Fabricante.Amd => TipoCodificador.Amf,
            _ => TipoCodificador.X264,
        };

    /// <summary>Ids dos codificadores no OBS. O NVENC mudou de nome no OBS 31.</summary>
    public static string IdCodificador(TipoCodificador tipo, bool av1, Version? versaoObs)
    {
        var obs31 = versaoObs is null || versaoObs.Major >= 31;
        return (tipo, av1) switch
        {
            (TipoCodificador.Nvenc, false) => obs31 ? "obs_nvenc_h264_tex" : "jim_nvenc",
            (TipoCodificador.Nvenc, true) => obs31 ? "obs_nvenc_av1_tex" : "jim_av1_nvenc",
            (TipoCodificador.QuickSync, false) => "obs_qsv11_v2",
            (TipoCodificador.QuickSync, true) => "obs_qsv11_av1",
            (TipoCodificador.Amf, false) => "h264_texture_amf",
            (TipoCodificador.Amf, true) => "av1_texture_amf",
            _ => "obs_x264",
        };
    }
}
