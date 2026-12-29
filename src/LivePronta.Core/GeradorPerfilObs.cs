using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LivePronta.Core;

/// <summary>
/// Escreve um perfil NOVO do OBS ("WABEST Live Pronta") a partir de um <see cref="PlanoLive"/>.
/// Regras de segurança:
/// - nunca altera nem apaga outros perfis; se o perfil do programa já existir, a versão anterior vira backup;
/// - só funciona com o OBS fechado (quem chama confere);
/// - as chaves vão só para os arquivos do próprio OBS e nunca para log ou relatório.
/// A pasta raiz é parâmetro: os testes usam uma pasta temporária, nunca o OBS de verdade.
/// </summary>
public static class GeradorPerfilObs
{
    public const string NomePerfil = "WABEST Live Pronta";
    public const string PastaPerfil = "WABEST_Live_Pronta";
    public const string IdEncoderDoObs = "<OBS_STREAMING_ENCODER>";

    public static string PastaObsPadrao =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "obs-studio");

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static readonly UTF8Encoding Utf8SemBom = new(false);

    /// <summary>Cria o perfil e devolve a pasta dele. Se já existia, a versão anterior é renomeada para backup.</summary>
    public static string Gerar(PlanoLive plano, string pastaObs, DateTime? agora = null)
    {
        var pasta = Path.Combine(pastaObs, "basic", "profiles", PastaPerfil);
        var login = plano.Principal.PelaConta ? SecoesYouTube(Path.Combine(pasta, "basic.ini")) : [];
        if (Directory.Exists(pasta))
            Directory.Move(pasta, $"{pasta}.antes-{(agora ?? DateTime.Now):yyyyMMdd-HHmmss}");
        Directory.CreateDirectory(pasta);

        File.WriteAllText(Path.Combine(pasta, "basic.ini"), BasicIni(plano) + string.Concat(login.Select(l => l + Environment.NewLine)), new UTF8Encoding(true));
        Escrever(Path.Combine(pasta, "service.json"), Servico(plano.Principal));
        Escrever(Path.Combine(pasta, "streamEncoder.json"), ParametrosVideo(plano.CodificacaoPrincipal));
        if (plano.Adicionais.Count > 0)
            Escrever(Path.Combine(pasta, "obs-multi-rtmp.json"), MultiRtmp(plano));
        return pasta;
    }

    /// <summary>A pessoa já conectou a conta do YouTube no perfil do programa?</summary>
    public static bool ContaYouTubeConectada(string pastaObs) =>
        SecoesYouTube(Path.Combine(pastaObs, "basic", "profiles", PastaPerfil, "basic.ini")).Any(l => l.StartsWith("RefreshToken=", StringComparison.Ordinal) && l.Length > "RefreshToken=".Length);

    /// <summary>
    /// As seções que o próprio OBS gravou sobre a conta do YouTube neste perfil. Servem só para não pedir o login de novo
    /// quando o MESMO perfil é refeito: nunca vêm de outro perfil, nem vão para a tela, relatório ou arquivo do programa.
    /// </summary>
    private static List<string> SecoesYouTube(string ini)
    {
        var l = new List<string>();
        if (!File.Exists(ini)) return l;
        var linhas = File.ReadAllLines(ini, Encoding.UTF8);
        if (!linhas.Any(x => x.Trim().StartsWith("Type=YouTube", StringComparison.Ordinal))) return l;   // [Auth] de outra plataforma não serve
        var dentro = false;
        foreach (var x in linhas)
        {
            var t = x.Trim();
            if (t.StartsWith('[') && t.EndsWith(']')) dentro = t == "[Auth]" || t.StartsWith("[YouTube", StringComparison.Ordinal);
            if (dentro && t.Length > 0) l.Add(x);
        }
        return l;
    }

    /// <summary>
    /// Torna o perfil do programa o perfil ativo do OBS, gravando [Basic] Profile/ProfileDir no user.ini
    /// (OBS 31+; no 30 é o global.ini). Com ativarCenas, a coleção de cenas do programa também vira a ativa
    /// (SceneCollection/SceneCollectionFile). Guarda uma cópia do arquivo antes. Não mexe em nenhuma outra linha.
    /// </summary>
    public static string Ativar(string pastaObs, DateTime? agora = null, bool ativarCenas = false)
    {
        var ini = Path.Combine(pastaObs, "user.ini");
        if (!File.Exists(ini)) ini = Path.Combine(pastaObs, "global.ini");
        var linhas = File.Exists(ini) ? File.ReadAllLines(ini, Encoding.UTF8).ToList() : [];
        if (File.Exists(ini)) File.Copy(ini, $"{ini}.antes-wabest-{(agora ?? DateTime.Now):yyyyMMdd-HHmmss}");
        DefinirIni(linhas, "Basic", "Profile", NomePerfil);
        DefinirIni(linhas, "Basic", "ProfileDir", PastaPerfil);
        if (ativarCenas)
        {
            DefinirIni(linhas, "Basic", "SceneCollection", GeradorCenasObs.NomeColecao);
            DefinirIni(linhas, "Basic", "SceneCollectionFile", Path.GetFileNameWithoutExtension(GeradorCenasObs.ArquivoColecao));
        }
        File.WriteAllLines(ini, linhas, new UTF8Encoding(true));
        return ini;
    }

    /// <summary>
    /// O perfil que estava ativo antes do programa, tirado da cópia mais recente do ini. null = o perfil do programa
    /// não é o ativo, não há cópia ou o perfil antigo não existe mais.
    /// </summary>
    public static string? PerfilAnterior(string pastaObs) => Anterior(pastaObs) is { } a ? LerIni(a.Copia, "Profile") : null;

    /// <summary>Volta ao perfil anterior (e à coleção de cenas anterior, se a do programa for a ativa). Nada é apagado.</summary>
    public static string VoltarAoAnterior(string pastaObs, DateTime? agora = null)
    {
        var (ini, copia) = Anterior(pastaObs) ?? throw new InvalidOperationException("Não achei o perfil anterior. No OBS, escolha o seu perfil no menu Perfil.");
        var linhas = File.ReadAllLines(ini, Encoding.UTF8).ToList();
        var nome = LerIni(copia, "Profile")!;
        var chaves = new List<string> { "Profile", "ProfileDir" };
        if (LerIni(linhas, "SceneCollection") == GeradorCenasObs.NomeColecao) chaves.AddRange(["SceneCollection", "SceneCollectionFile"]);
        File.Copy(ini, $"{ini}.antes-voltar-{(agora ?? DateTime.Now):yyyyMMdd-HHmmss}");
        foreach (var c in chaves)
            if (LerIni(copia, c) is { } v) DefinirIni(linhas, "Basic", c, v);
        File.WriteAllLines(ini, linhas, new UTF8Encoding(true));
        return nome;
    }

    private static (string Ini, List<string> Copia)? Anterior(string pastaObs)
    {
        var ini = Path.Combine(pastaObs, "user.ini");
        if (!File.Exists(ini)) ini = Path.Combine(pastaObs, "global.ini");
        if (!File.Exists(ini) || LerIni(File.ReadAllLines(ini, Encoding.UTF8), "ProfileDir") != PastaPerfil) return null;
        foreach (var arq in Directory.GetFiles(pastaObs, Path.GetFileName(ini) + ".antes-wabest-*").OrderByDescending(x => x, StringComparer.Ordinal))
        {
            var copia = File.ReadAllLines(arq, Encoding.UTF8).ToList();
            if (LerIni(copia, "ProfileDir") is { } dir && dir != PastaPerfil && LerIni(copia, "Profile") is not null
                && Directory.Exists(Path.Combine(pastaObs, "basic", "profiles", dir))) return (ini, copia);
        }
        return null;
    }

    private static string? LerIni(IEnumerable<string> linhas, string chave)
    {
        var dentro = false;
        foreach (var l in linhas.Select(x => x.Trim()))
        {
            if (l.StartsWith('[') && l.EndsWith(']')) dentro = l == "[Basic]";
            else if (dentro && l.StartsWith(chave + "=", StringComparison.Ordinal) && l.Length > chave.Length + 1) return l[(chave.Length + 1)..];
        }
        return null;
    }

    internal static string BasicIni(PlanoLive p)
    {
        var largura = p.Altura * 16 / 9;
        var sb = new StringBuilder();
        void Secao(string nome, params (string Chave, object Valor)[] itens)
        {
            sb.Append('[').Append(nome).AppendLine("]");
            foreach (var (k, v) in itens) sb.Append(k).Append('=').AppendLine(Convert.ToString(v, CultureInfo.InvariantCulture));
            sb.AppendLine();
        }
        Secao("General", ("Name", NomePerfil));
        Secao("Output", ("Mode", "Advanced"), ("Reconnect", "true"), ("RetryDelay", 2), ("MaxRetries", 25),
            ("DynamicBitrate", "true"), ("NewSocketLoopEnable", "true"));
        Secao("AdvOut", ("Encoder", p.CodificacaoPrincipal.IdObs), ("ApplyServiceSettings", "true"), ("TrackIndex", 1),
            ("AudioEncoder", "ffmpeg_aac"), ("Track1Bitrate", 160), ("RecFormat2", "hybrid_mp4"), ("RecEncoder", "none"),
            ("RecAudioEncoder", "none"), ("RecTracks", 1));
        Secao("Video", ("BaseCX", largura), ("BaseCY", p.Altura), ("OutputCX", largura), ("OutputCY", p.Altura),
            ("FPSType", 0), ("FPSCommon", p.Qps), ("ColorFormat", "NV12"), ("ColorSpace", "709"), ("ColorRange", "Partial"));
        Secao("Audio", ("SampleRate", 48000), ("ChannelSetup", "Stereo"));
        return sb.ToString();
    }

    internal static JsonObject Servico(Destino d) => d.Plataforma switch
    {
        Plataforma.YouTube => new JsonObject
        {
            ["type"] = "rtmp_common",
            ["settings"] = new JsonObject { ["service"] = "YouTube - RTMPS", ["protocol"] = "RTMPS", ["server"] = d.ServidorEfetivo, ["key"] = d.Chave.Trim(), ["bwtest"] = false },
        },
        Plataforma.Twitch => new JsonObject
        {
            ["type"] = "rtmp_common",
            ["settings"] = new JsonObject { ["service"] = "Twitch", ["server"] = "auto", ["key"] = d.Chave.Trim(), ["bwtest"] = false },
        },
        _ => new JsonObject
        {
            ["type"] = "rtmp_custom",
            ["settings"] = new JsonObject { ["server"] = d.ServidorEfetivo, ["key"] = d.Chave.Trim(), ["use_auth"] = false, ["bwtest"] = false },
        },
    };

    internal static JsonObject ParametrosVideo(Codificacao c) => new()
    {
        ["rate_control"] = "CBR",
        ["bitrate"] = c.Kbps,
        ["keyint_sec"] = 2,
    };

    /// <summary>
    /// Destinos adicionais no plugin obs-multi-rtmp, no mesmo formato do setup do canal.
    /// Com 1 codificação, o vídeo usa o codificador da saída principal (<see cref="IdEncoderDoObs"/>).
    /// Com 2 (AV1 no YouTube), as outras compartilham um H.264 próprio.
    /// </summary>
    internal static JsonObject MultiRtmp(PlanoLive p)
    {
        var ids = new HashSet<string>();
        string NovoId() { string id; do id = Random.Shared.Next(100_000_000, int.MaxValue).ToString(CultureInfo.InvariantCulture); while (!ids.Add(id)); return id; }

        var idAudio = NovoId();
        var audio = new JsonArray(new JsonObject
        {
            ["id"] = idAudio,
            ["encoder"] = "ffmpeg_aac",
            ["mixerId"] = 0,
            ["audioTracks"] = new JsonArray(new JsonObject { ["mixer_track"] = 1, ["output_track"] = 1 }),
            ["param"] = new JsonObject { ["bitrate"] = 160 },
        });

        var videos = new JsonArray();
        var idVideo = IdEncoderDoObs;
        if (p.CodificacaoCompartilhada is { } c)
        {
            idVideo = NovoId();
            var param = ParametrosVideo(c);
            videos.Add(new JsonObject { ["id"] = idVideo, ["encoder"] = c.IdObs, ["fps-denumerator"] = 1, ["param"] = param });
        }

        var alvos = new JsonArray();
        foreach (var d in p.Adicionais)
            alvos.Add(new JsonObject
            {
                ["id"] = NovoId(),
                ["name"] = d.NomeExibido,
                ["enabled"] = true,
                ["sync-start"] = true,
                ["sync-stop"] = true,
                ["protocol"] = "RTMP",
                ["audio-config"] = idAudio,
                ["video-config"] = idVideo,
                ["service-param"] = new JsonObject { ["server"] = d.ServidorEfetivo, ["key"] = d.Chave.Trim(), ["use_auth"] = false },
                ["output-param"] = new JsonObject
                {
                    ["bind_ip"] = "default",
                    ["drop_threshold_ms"] = 700,
                    ["pframe_drop_threshold_ms"] = 900,
                    ["max_shutdown_time_sec"] = 30,
                    ["new_socket_loop_enabled"] = false,
                    ["low_latency_mode_enabled"] = false,
                },
            });

        return new JsonObject { ["targets"] = alvos, ["video_configs"] = videos, ["audio_configs"] = audio };
    }

    private static void Escrever(string arquivo, JsonNode conteudo) =>
        File.WriteAllText(arquivo, conteudo.ToJsonString(Json), Utf8SemBom);

    internal static void DefinirIni(List<string> linhas, string secao, string chave, string valor)
    {
        var dentro = false; var fimSecao = -1;
        for (var i = 0; i < linhas.Count; i++)
        {
            var l = linhas[i].Trim();
            if (l.StartsWith('[') && l.EndsWith(']'))
            {
                if (dentro && fimSecao < 0) fimSecao = i;
                dentro = l[1..^1] == secao;
                continue;
            }
            if (dentro && l.StartsWith(chave + "=", StringComparison.Ordinal)) { linhas[i] = $"{chave}={valor}"; return; }
        }
        if (dentro) { linhas.Add($"{chave}={valor}"); return; }
        if (fimSecao >= 0) { linhas.Insert(fimSecao, $"{chave}={valor}"); return; }
        linhas.Add($"[{secao}]"); linhas.Add($"{chave}={valor}");
    }
}
