using System.Text.Json;

namespace LivePronta.Core;

/// <summary>
/// O que a pessoa escolheu na tela. As CHAVES ficam só na memória enquanto a tela está aberta e vão direto para o OBS:
/// o arquivo de escolhas salvas nunca as contém (regra do Preparar Live: lembrar a última escolha, sem segredos).
/// </summary>
public sealed class Escolhas
{
    public bool YouTube { get; set; }
    public bool Twitch { get; set; }
    public bool Kick { get; set; }
    public bool Outra { get; set; }

    /// <summary>YouTube pela conta conectada no OBS (a live encerra sozinha) em vez da chave.</summary>
    public bool YouTubePelaConta { get; set; } = true;
    public string ChaveYouTube { get; set; } = "";
    public string ChaveTwitch { get; set; } = "";
    public string ChaveKick { get; set; } = "";
    public string ChaveOutra { get; set; } = "";

    public string ServidorKick { get; set; } = "";
    public string NomeOutra { get; set; } = "";
    public string ServidorOutra { get; set; } = "";

    /// <summary>Índice em <see cref="RegrasEscolhas.Qualidades"/>.</summary>
    public int Qualidade { get; set; } = -1;
    /// <summary>Nome da opção de áudio (ex.: "Fuxi-H6" ou "Áudio/mic padrão").</summary>
    public string? Audio { get; set; }
    /// <summary>Criar e usar as cenas prontas do programa. null = decidir pelo OBS da pessoa (sem cenas próprias → sim).</summary>
    public bool? UsarCenasProntas { get; set; }

    /// <summary>Lugar da câmera pequena na cena Gameplay.</summary>
    public PosicaoCamera CameraNoJogo { get; set; }

    public int QuantasPlataformas => new[] { YouTube, Twitch, Kick, Outra }.Count(x => x);

    public IReadOnlyList<Destino> Destinos()
    {
        var l = new List<Destino>();
        if (YouTube) l.Add(YouTubePelaConta ? new Destino(Plataforma.YouTube, "", PelaConta: true) : new Destino(Plataforma.YouTube, ChaveYouTube));
        if (Twitch) l.Add(new Destino(Plataforma.Twitch, ChaveTwitch));
        if (Kick) l.Add(new Destino(Plataforma.Kick, ChaveKick, ServidorKick));
        if (Outra) l.Add(new Destino(Plataforma.Outra, ChaveOutra, ServidorOutra, NomeOutra));
        return l;
    }
}

public static class RegrasEscolhas
{
    /// <summary>Qualidades oferecidas na lista, da mais leve para a mais pesada (faixas do plano).</summary>
    public static readonly IReadOnlyList<Qualidade> Qualidades =
    [
        CalculadoraVeredito.Q720p30, CalculadoraVeredito.Q720p30Alta, CalculadoraVeredito.Q1080p30, CalculadoraVeredito.Q1080p60,
    ];

    /// <summary>Índice da qualidade sugerida pelo veredito para N plataformas (ou a mais leve).</summary>
    public static int Sugerida(Veredito v, int plataformas)
    {
        var s = v.Sugestoes.FirstOrDefault(x => x.Plataformas == Math.Clamp(plataformas, 1, 3));
        var q = s?.Qualidade ?? v.Sugestoes.LastOrDefault(x => x.DentroDoRecomendado)?.Qualidade;
        var i = q is null ? -1 : Qualidades.ToList().IndexOf(q);
        return i < 0 ? 0 : i;
    }

    /// <summary>
    /// Avisos da tela, sem bloquear (decisão do plano: tudo é configurável, o programa só avisa o risco).
    /// Só a falta de plataforma ou de chave/servidor impede seguir.
    /// </summary>
    public static (bool PodeSeguir, IReadOnlyList<string> Mensagens) Validar(Escolhas e, Veredito? v, double? uploadMbps)
    {
        var msgs = new List<string>();
        var pode = true;
        if (e.QuantasPlataformas == 0) { msgs.Add("Marque pelo menos uma plataforma."); pode = false; }

        foreach (var d in e.Destinos())
        {
            if (!d.TemChave) { msgs.Add($"{d.NomeExibido}: cole a chave de transmissão."); pode = false; }
            else if (d.ServidorEfetivo is null) { msgs.Add($"{d.NomeExibido}: cole o servidor (URL) do painel da plataforma."); pode = false; }
            else if (!d.ServidorEfetivo.StartsWith("rtmp://", StringComparison.OrdinalIgnoreCase) && !d.ServidorEfetivo.StartsWith("rtmps://", StringComparison.OrdinalIgnoreCase))
            { msgs.Add($"{d.NomeExibido}: o servidor precisa começar com rtmp:// ou rtmps://."); pode = false; }
        }
        if (e.Outra && string.IsNullOrWhiteSpace(e.NomeOutra)) msgs.Add("Dê um nome à outra plataforma (ex.: Starvios), para aparecer no OBS.");

        if (v is not null && e.QuantasPlataformas > v.MaxPlataformas && v.MaxPlataformas > 0)
            msgs.Add($"Atenção: o recomendado para a sua internet é até {v.MaxPlataformas} plataforma(s). Com {e.QuantasPlataformas}, a live pode travar.");

        if (e.Qualidade >= 0 && e.Qualidade < Qualidades.Count && uploadMbps is { } up && e.QuantasPlataformas > 0)
        {
            var q = Qualidades[e.Qualidade];
            var precisa = q.Kbps * e.QuantasPlataformas / 1000.0 / PlanejadorLive.Folga;
            if (precisa > up)
                msgs.Add($"Atenção: {q} em {e.QuantasPlataformas} plataforma(s) pede cerca de {precisa:0} Mbps de upload, e o seu é {up:0}. Risco de travar.");
            if (v is not null && e.Qualidade > Sugerida(v, e.QuantasPlataformas))
                msgs.Add("Qualidade acima da sugerida para este PC: o teste de 2 minutos vai mostrar se aguenta.");
        }
        if (e.Audio is null) msgs.Add("Escolha o áudio da live (headset ou Áudio/mic padrão).");
        return (pode, msgs);
    }

    // ---------- última escolha (sem chaves) ----------

    private sealed record Salvo(bool YouTube, bool Twitch, bool Kick, bool Outra, string ServidorKick, string NomeOutra, string ServidorOutra, int Qualidade, string? Audio, bool? UsarCenasProntas = null, PosicaoCamera CameraNoJogo = PosicaoCamera.CentroDeBaixo, bool YouTubePelaConta = true);

    public static string ArquivoPadrao => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WABEST Live Pronta", "escolhas.json");

    public static void Salvar(Escolhas e, string arquivo)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(arquivo)!);
        var s = new Salvo(e.YouTube, e.Twitch, e.Kick, e.Outra, e.ServidorKick, e.NomeOutra, e.ServidorOutra, e.Qualidade, e.Audio, e.UsarCenasProntas, e.CameraNoJogo, e.YouTubePelaConta);
        File.WriteAllText(arquivo, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
    }

    public static Escolhas Carregar(string arquivo)
    {
        try
        {
            if (File.Exists(arquivo) && JsonSerializer.Deserialize<Salvo>(File.ReadAllText(arquivo)) is { } s)
                return new Escolhas
                {
                    YouTube = s.YouTube, Twitch = s.Twitch, Kick = s.Kick, Outra = s.Outra, ServidorKick = s.ServidorKick ?? "",
                    NomeOutra = s.NomeOutra ?? "", ServidorOutra = s.ServidorOutra ?? "", Qualidade = s.Qualidade, Audio = s.Audio, UsarCenasProntas = s.UsarCenasProntas, CameraNoJogo = s.CameraNoJogo, YouTubePelaConta = s.YouTubePelaConta,
                };
        }
        catch (JsonException) { }
        return new Escolhas { YouTube = true };
    }
}
