using LivePronta.Core;

namespace LivePronta.Core.Tests;

public class TesteLiveTests
{
    // trecho real: live de 21/12 (YouTube + multi-rtmp + gravação + vertical), só as linhas de resumo
    private static readonly string[] Live2112 =
    [
        "18:51:50.000: OBS 33.0.3 (64-bit, windows)",
        "18:56:13.047: ==== Recording Start ===============================================",
        "18:56:14.515: ==== Streaming Start ===============================================",
        "20:43:23.867: Output 'adv_stream': Total frames output: 385720",
        "20:43:23.867: Output 'adv_stream': Total drawn frames: 385328 (385852 attempted)",
        "20:43:23.867: Output 'adv_stream': Number of lagged frames due to rendering lag/stalls: 524 (0.1%)",
        "21:28:58.673: Output 'multi-output': Total frames output: 549804 (549914 attempted)",
        "21:28:58.673: Output 'multi-output': Total drawn frames: 549294 (550028 attempted)",
        "21:28:58.673: Output 'multi-output': Number of lagged frames due to rendering lag/stalls: 734 (0.1%)",
        "21:28:58.673: Output 'multi-output': Number of dropped frames due to insufficient bandwidth/connection stalls: 110 (0.0%)",
        "21:28:58.728: ==== Streaming Stop ================================================",
        "21:28:58.798: Output 'adv_file_output': Total frames output: 549928",
        "21:28:58.798: Output 'adv_file_output': Total drawn frames: 549211 (549945 attempted)",
        "21:28:58.798: Output 'adv_file_output': Number of lagged frames due to rendering lag/stalls: 734 (0.1%)",
        "21:28:58.800: ==== Recording Stop ================================================",
        "21:28:58.808: Video stopped, number of skipped frames due to encoding lag: 3165/549937 (0.6%)",
        "21:28:59.046: Output 'Vertical Backtrack': Number of lagged frames due to rendering lag/stalls: 734 (0.1%)",
        "21:28:59.239: Video stopped, number of skipped frames due to encoding lag: 769/549872 (0.1%)",
    ];

    // trecho real: live de 20/12 que travou (render 1,6% e codificação 2,5%)
    private static readonly string[] Live2012 =
    [
        "18:54:39.563: ==== Recording Start ===============================================",
        "18:54:40.971: ==== Streaming Start ===============================================",
        "19:31:57.079: Output 'adv_stream': Total frames output: 134120",
        "19:31:57.079: Output 'adv_stream': Total drawn frames: 132113 (134253 attempted)",
        "19:31:57.079: Output 'adv_stream': Number of lagged frames due to rendering lag/stalls: 2140 (1.6%)",
        "19:35:24.016: ==== Recording Stop ================================================",
        "19:35:26.155: Video stopped, number of skipped frames due to encoding lag: 3727/146793 (2.5%)",
        "19:35:38.049: ==== Streaming Stop ================================================",
    ];

    [Fact]
    public void Le_a_live_real_de_21_12_e_aprova()
    {
        var s = LeitorLogObs.UltimaSessao(Live2112)!;
        Assert.True(s.Transmitiu && s.Gravou && s.Encerrada);
        Assert.Equal(3165, s.Codificacao);                       // pior codificador (o principal, 0,6%)
        Assert.Equal(110, s.Rede);
        Assert.InRange(SessaoObs.Pct(s.Renderizacao, s.RenderizacaoTotal), 0.1, 0.2);
        Assert.Equal(new TimeSpan(0, 2, 32, 45, 753), s.Duracao); // 18:56:13.047 → última parada 21:28:58.800

        var r = RegrasTeste.Avaliar(s, 3);
        Assert.Equal(ResultadoTeste.Aprovado, r.Resultado);
        Assert.All(r.Linhas, l => Assert.True(l.Ok));
    }

    [Fact]
    public void Live_que_travou_reprova_e_sugere_descer_uma_faixa()
    {
        var r = RegrasTeste.Avaliar(LeitorLogObs.UltimaSessao(Live2012), 3);
        Assert.Equal(ResultadoTeste.Reprovado, r.Resultado);
        Assert.False(r.Linhas[0].Ok);                            // renderização 1,6%
        Assert.False(r.Linhas[1].Ok);                            // codificação 2,5%
        Assert.True(r.Linhas[2].Ok);                             // rede: sem perda
        Assert.Equal(2, r.QualidadeSugerida);
        Assert.Contains(r.Sugestoes, x => x.Contains("1080p 30"));
        Assert.Contains("2,5%", r.Linhas[1].Explicacao);
    }

    [Fact]
    public void Conta_so_a_ultima_sessao_e_nao_desde_a_abertura_do_OBS()
    {
        var s = LeitorLogObs.Sessoes([.. Live2012, .. Teste(2, render: 0, cod: 10, total: 7200)]);
        Assert.Equal(2, s.Count);
        Assert.Equal(10, s[^1].Codificacao);
        Assert.Equal(ResultadoTeste.Aprovado, RegrasTeste.Avaliar(LeitorLogObs.UltimaSessao([.. Live2012, .. Teste(2, 0, 10, 7200)]), 3).Resultado);
    }

    // com zero perda o OBS não escreve NENHUMA linha de perda, nem o "Video stopped" (caso do 1º testador, 22/12)
    private static string[] Perfeito(params string[] extras) =>
    [
        "11:40:00.000: ==== Streaming Start ===============================================",
        "11:42:30.000: Output 'adv_stream': Total frames output: 4500",
        "11:42:30.000: Output 'adv_stream': Total drawn frames: 4500",
        .. extras,
        "11:42:30.100: ==== Streaming Stop ================================================",
    ];

    [Fact]
    public void Teste_perfeito_e_encontrado_e_aprovado()
    {
        var r = RegrasTeste.Avaliar(LeitorLogObs.UltimaSessao(Perfeito()), 2);
        Assert.Equal(ResultadoTeste.Aprovado, r.Resultado);
        Assert.Equal(new TimeSpan(0, 0, 2, 30, 100), r.Duracao);
    }

    [Fact]
    public void Plataforma_adicional_que_nao_recebeu_nada_reprova_sem_descer_a_qualidade()
    {
        var r = RegrasTeste.Avaliar(LeitorLogObs.UltimaSessao(Perfeito()), 2, plataformasAdicionais: 1);
        Assert.Equal(ResultadoTeste.Reprovado, r.Resultado);
        Assert.Null(r.QualidadeSugerida);
        Assert.Contains(r.Sugestoes, x => x.Contains("Só 1 de 2"));

        var ok = LeitorLogObs.UltimaSessao(Perfeito("11:42:30.050: Output 'multi-output': Total frames output: 4500"));
        Assert.Equal(ResultadoTeste.Aprovado, RegrasTeste.Avaliar(ok, 2, plataformasAdicionais: 1).Resultado);
    }

    [Fact]
    public void Transmissao_parada_com_gravacao_rodando_pede_para_parar_tudo()
    {
        var s = LeitorLogObs.UltimaSessao(["11:39:59.000: ==== Recording Start ====", .. Perfeito()]);
        Assert.Contains("ainda não terminou", RegrasTeste.Avaliar(s, 2).Titulo);
    }

    [Fact]
    public void Gravacao_testa_so_o_PC()
    {
        string[] g =
        [
            "16:44:41.321: ==== Recording Start ===============================================",
            "16:46:49.017: Output 'adv_file_output': Total frames output: 7680",
            "16:46:49.017: Output 'adv_file_output': Total drawn frames: 7670 (7680 attempted)",
            "16:46:49.017: Output 'adv_file_output': Number of lagged frames due to rendering lag/stalls: 10 (0.1%)",
            "16:46:49.021: Video stopped, number of skipped frames due to encoding lag: 5/7680 (0.1%)",
            "16:46:49.023: ==== Recording Stop ================================================",
        ];
        var r = RegrasTeste.Avaliar(LeitorLogObs.UltimaSessao(g), 1);
        Assert.Equal(ResultadoTeste.Aprovado, r.Resultado);
        Assert.False(r.Linhas[2].Medido);
        Assert.Contains("internet não testada", r.Titulo);
    }

    [Fact]
    public void Teste_curto_e_inconclusivo() =>
        Assert.Equal(ResultadoTeste.Inconclusivo, RegrasTeste.Avaliar(LeitorLogObs.UltimaSessao(Teste(0.5, 0, 0, 1800)), 3).Resultado);

    [Fact]
    public void Sem_sessao_encerrada_e_inconclusivo()
    {
        Assert.Equal(ResultadoTeste.Inconclusivo, RegrasTeste.Avaliar(LeitorLogObs.UltimaSessao(Live2112[..5]), 3).Resultado);
        Assert.Equal(ResultadoTeste.Inconclusivo, RegrasTeste.Avaliar(null, 3).Resultado);
    }

    [Fact]
    public void So_rede_ruim_na_faixa_mais_leve_pede_cabo_sem_descer()
    {
        var r = RegrasTeste.Avaliar(LeitorLogObs.UltimaSessao(Teste(2, 0, 0, 3600, perdidos: 200)), 0);
        Assert.Equal(ResultadoTeste.Reprovado, r.Resultado);
        Assert.Null(r.QualidadeSugerida);
        Assert.Contains(r.Sugestoes, x => x.Contains("cabo"));
    }

    [Fact]
    public void So_renderizacao_ruim_nao_manda_descer_a_qualidade()
    {
        var r = RegrasTeste.Avaliar(LeitorLogObs.UltimaSessao(Teste(2, render: 200, cod: 0, total: 7200)), 3);
        Assert.Equal(ResultadoTeste.Reprovado, r.Resultado);
        Assert.Null(r.QualidadeSugerida);
        Assert.Contains(r.Sugestoes, x => x.Contains("FPS do jogo"));
    }

    [Fact]
    public void Le_o_log_mesmo_aberto_pelo_OBS()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "wabest-logs-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(LeitorLogObs.PastaLogs(pasta));
            var arq = Path.Combine(LeitorLogObs.PastaLogs(pasta), "2026-12-21 22-00-00.txt");
            File.WriteAllLines(arq, Live2112);
            using var aberto = new FileStream(arq, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite); // como o OBS deixa
            Assert.Equal(arq, LeitorLogObs.LogMaisRecente(pasta));
            Assert.NotNull(LeitorLogObs.UltimaSessao(LeitorLogObs.LerLinhas(arq)));
            Assert.Null(LeitorLogObs.LogMaisRecente(pasta, DateTime.Now.AddMinutes(5)));
        }
        finally { try { Directory.Delete(pasta, true); } catch { } }
    }

    /// <summary>Uma transmissão sintética de N minutos começando às 22:00.</summary>
    private static string[] Teste(double minutos, long render, long cod, long total, long perdidos = 0)
    {
        var fim = TimeSpan.FromHours(22) + TimeSpan.FromMinutes(minutos);
        var h = $"{fim:hh\\:mm\\:ss}.000";
        var l = new List<string>
        {
            "22:00:00.000: ==== Streaming Start ===============================================",
            $"{h}: Output 'adv_stream': Total frames output: {total}",
            $"{h}: Output 'adv_stream': Total drawn frames: {total - render} ({total} attempted)",
            $"{h}: Output 'adv_stream': Number of lagged frames due to rendering lag/stalls: {render} (0.0%)",
        };
        if (perdidos > 0) l.Add($"{h}: Output 'adv_stream': Number of dropped frames due to insufficient bandwidth/connection stalls: {perdidos} (5.0%)");
        l.Add($"{h}: ==== Streaming Stop ================================================");
        l.Add($"{h}: Video stopped, number of skipped frames due to encoding lag: {cod}/{total} (0.0%)");
        return [.. l];
    }
}
