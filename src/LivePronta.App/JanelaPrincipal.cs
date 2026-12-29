using System.Text;
using LivePronta.Core;

namespace LivePronta.App;

/// <summary>Três passos: Diagnóstico → Escolhas → Resumo. Nada é alterado no PC antes do botão final e da confirmação.</summary>
internal sealed class JanelaPrincipal : Form
{
    // cores do canal (as mesmas do Preparar Live)
    internal static readonly Color Navy = Color.FromArgb(3, 28, 53), Azul = Color.FromArgb(11, 61, 117),
        Amarelo = Color.FromArgb(245, 204, 64), Cinza = Color.FromArgb(190, 205, 225),
        Verde = Color.FromArgb(140, 230, 160), Vermelho = Color.FromArgb(255, 140, 130), Campo = Color.FromArgb(8, 44, 82);

    private readonly string? _pastaObsTeste;
    private readonly bool _semAudioWindows;
    private readonly Label _passos = new();
    private readonly Panel _conteudo = new() { Dock = DockStyle.Fill, Padding = new Padding(24, 12, 24, 12), AutoScroll = true };
    private readonly Button _voltar = Botao("◀  Voltar", false), _proximo = Botao("Próximo  ▶", true);
    private int _passo;

    // dados entre os passos
    internal Diagnostico? Diag;
    internal Veredito? Ver;
    internal IReadOnlyList<OpcaoAudio> OpcoesAudio = [];
    internal Escolhas Esc = RegrasEscolhas.Carregar(RegrasEscolhas.ArquivoPadrao);

    public JanelaPrincipal(string? pastaObsTeste, bool semAudioWindows = false)
    {
        _pastaObsTeste = pastaObsTeste; _semAudioWindows = semAudioWindows || pastaObsTeste is not null;
        Text = "WABEST Live Pronta — para OBS" + (pastaObsTeste is not null ? "  (modo de teste)" : semAudioWindows ? "  (teste: sem mexer no áudio do Windows)" : "");
        ClientSize = new Size(920, 760); MinimumSize = new Size(820, 600);
        StartPosition = FormStartPosition.CenterScreen; BackColor = Navy; ForeColor = Color.White;
        Font = new Font("Segoe UI", 10f);

        var topo = new Panel { Dock = DockStyle.Top, Height = 96, BackColor = Color.FromArgb(1, 14, 28) };
        topo.Controls.Add(Rotulo("WABEST LIVE PRONTA", 24, 12, 22, FontStyle.Bold, Amarelo));
        topo.Controls.Add(Rotulo("Seu OBS pronto para live no YouTube, Twitch, Kick e outras  ·  uma ideia do canal WABEST GAMES", 27, 54, 10, FontStyle.Regular, Cinza));
        var faixa = new Panel { Dock = DockStyle.Top, Height = 3, BackColor = Amarelo };
        _passos.Dock = DockStyle.Top; _passos.Height = 40; _passos.Padding = new Padding(24, 10, 0, 0);
        _passos.Font = new Font("Segoe UI", 11f, FontStyle.Bold);

        var rodape = new Panel { Dock = DockStyle.Bottom, Height = 64, BackColor = Color.FromArgb(1, 14, 28) };
        _voltar.Location = new Point(24, 12); _proximo.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _proximo.Location = new Point(rodape.Width - 24 - _proximo.Width, 12);
        rodape.Controls.AddRange([_voltar, _proximo]);
        rodape.Resize += (_, _) => _proximo.Left = rodape.Width - 24 - _proximo.Width;
        _voltar.Click += (_, _) => IrPara(_passo - 1);
        _proximo.Click += (_, _) => Avancar();

        Controls.Add(_conteudo); Controls.Add(_passos); Controls.Add(faixa); Controls.Add(topo); Controls.Add(rodape);
        IrPara(0);
    }

    internal void IrPara(int passo)
    {
        _passo = Math.Clamp(passo, 0, 3);
        _passos.Text = string.Join("     ›     ", new[] { "1  Diagnóstico", "2  Escolhas", "3  Resumo", "4  Teste" }
            .Select((t, i) => i == _passo ? $"[ {t} ]" : t));
        _passos.ForeColor = Amarelo;
        _conteudo.Controls.Clear();
        _voltar.Visible = _passo > 0;
        switch (_passo)
        {
            case 0: MontarDiagnostico(); break;
            case 1: MontarEscolhas(); break;
            case 2: MontarResumo(); break;
            default: MontarTeste(); break;
        }
    }

    private void Avancar()
    {
        if (_passo >= 1) RegrasEscolhas.Salvar(Esc, RegrasEscolhas.ArquivoPadrao);
        if (_passo < 2) IrPara(_passo + 1); else if (_passo == 2) CriarPerfil(); else Close();
    }

    // ================= 1) Diagnóstico =================
    private void MontarDiagnostico()
    {
        var lista = Pilha();
        lista.Controls.Add(Titulo("O que o seu PC e a sua internet aguentam"));
        lista.Controls.Add(Texto("O programa lê o computador e mede o upload por cerca de 12 segundos. Nada é alterado. Evite usar a internet durante a medição.", Cinza));
        var analisar = Botao(Diag is null ? "▶  Analisar meu PC" : "⟳  Analisar de novo", true); analisar.Width = 220;
        analisar.Margin = new Padding(0, 8, 0, 12);
        lista.Controls.Add(analisar);
        analisar.Click += async (_, _) =>
        {
            analisar.Enabled = false; _proximo.Enabled = false; analisar.Text = "Analisando…";
            try { await Analisar(); } catch (Exception e) { MessageBox.Show(this, $"Não consegui analisar: {e.Message}", Text); }
            IrPara(0);
        };
        if (Diag is not null && Ver is not null) MostrarVeredito(lista);
        MostrarVoltarPerfil(lista);
        _proximo.Text = "Próximo  ▶";
        _proximo.Enabled = Ver?.AtendeMinimo == true;
        _conteudo.Controls.Add(lista);
    }

    private async Task Analisar()
    {
        var d = await Task.Run(() => new Diagnostico(LeitorComputador.LerSistema(), LeitorComputador.LerProcessador(), LeitorComputador.LerMemoriaGB(),
            LeitorComputador.LerPlacasVideo(), LeitorComputador.LerObs(), LeitorComputador.LerRede(), null));
        double? up = null;
        try { up = await TesteUpload.MedirMbpsAsync(TimeSpan.FromSeconds(12)); }
        catch (Exception e) { MessageBox.Show(this, $"Não consegui medir o upload ({e.Message}). Confira a internet e analise de novo.", Text); }
        Diag = d with { UploadMbps = up };
        Ver = CalculadoraVeredito.Calcular(Diag);
        OpcoesAudio = await Task.Run(() => ClassificadorAudio.Opcoes(LeitorAudio.ListarAtivos(), AjustesAudio.IdPadrao(TipoAudio.Saida), AjustesAudio.IdPadrao(TipoAudio.Entrada)));
        if (Esc.Qualidade < 0) Esc.Qualidade = RegrasEscolhas.Sugerida(Ver, Math.Max(1, Esc.QuantasPlataformas));
    }

    private void MostrarVeredito(FlowLayoutPanel lista)
    {
        foreach (var item in Ver!.Itens)
        {
            var (marca, cor) = item.Situacao switch { Situacao.Ok => ("✔", Verde), Situacao.Atencao => ("!", Amarelo), _ => ("✖", Vermelho) };
            lista.Controls.Add(Texto($"{marca}  {item.Item}: {item.Encontrado}", cor, 10.5f, FontStyle.Bold));
            if (item.Situacao != Situacao.Ok || item.Observacao is not null)
                lista.Controls.Add(Texto($"      mínimo: {item.Minimo}{(item.Observacao is null ? "" : "  ·  " + item.Observacao)}", Cinza, 9.5f));
        }
        var resumo = Texto(Ver.Resumo, Ver.AtendeMinimo ? Amarelo : Vermelho, 12f, FontStyle.Bold);
        resumo.Margin = new Padding(0, 14, 0, 4);
        lista.Controls.Add(resumo);
        foreach (var s in Ver.Sugestoes)
            lista.Controls.Add(Texto(s.DentroDoRecomendado ? $"   {s.Plataformas} plataforma(s): {s.Qualidade}" : $"   {s.Plataformas} plataforma(s): acima do recomendado (risco de travar)", Cinza));
    }

    // ================= 2) Escolhas =================
    private void MontarEscolhas()
    {
        var lista = Pilha();
        lista.Controls.Add(Titulo("Onde vai ser a live?"));
        lista.Controls.Add(Texto("Marque as plataformas. No YouTube, você pode conectar a conta; nas outras, cole a chave de transmissão (fica só no seu PC, dentro do OBS).", Cinza));

        var mensagens = Texto("", Amarelo, 9.5f);
        void Atualizar()
        {
            var (pode, msgs) = RegrasEscolhas.Validar(Esc, Ver, Diag?.UploadMbps);
            mensagens.Text = string.Join(Environment.NewLine, msgs.Select(m => "• " + m));
            _proximo.Enabled = pode && Esc.Audio is not null;
        }

        lista.Controls.Add(LinhaPlataforma("YouTube", () => Esc.YouTube, v => Esc.YouTube = v, () => Esc.ChaveYouTube, v => Esc.ChaveYouTube = v, null, Atualizar, conta: (() => Esc.YouTubePelaConta, v => Esc.YouTubePelaConta = v)));
        lista.Controls.Add(LinhaPlataforma("Twitch", () => Esc.Twitch, v => Esc.Twitch = v, () => Esc.ChaveTwitch, v => Esc.ChaveTwitch = v, null, Atualizar));
        lista.Controls.Add(LinhaPlataforma("Kick", () => Esc.Kick, v => Esc.Kick = v, () => Esc.ChaveKick, v => Esc.ChaveKick = v,
            ("Servidor (URL do painel da Kick)", () => Esc.ServidorKick, v => Esc.ServidorKick = v), Atualizar));
        lista.Controls.Add(LinhaPlataforma("Outra", () => Esc.Outra, v => Esc.Outra = v, () => Esc.ChaveOutra, v => Esc.ChaveOutra = v,
            ("Servidor (rtmp:// ou rtmps://)", () => Esc.ServidorOutra, v => Esc.ServidorOutra = v), Atualizar,
            ("Nome (ex.: Starvios)", () => Esc.NomeOutra, v => Esc.NomeOutra = v)));

        lista.Controls.Add(Titulo("Qualidade"));
        var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 360, BackColor = Campo, ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        var sugerida = Ver is null ? -1 : RegrasEscolhas.Sugerida(Ver, Math.Max(1, Esc.QuantasPlataformas));
        for (var i = 0; i < RegrasEscolhas.Qualidades.Count; i++)
            combo.Items.Add(RegrasEscolhas.Qualidades[i] + (i == sugerida ? "   (sugerida)" : ""));
        combo.SelectedIndex = Math.Clamp(Esc.Qualidade < 0 ? Math.Max(0, sugerida) : Esc.Qualidade, 0, combo.Items.Count - 1);
        Esc.Qualidade = combo.SelectedIndex;
        combo.SelectedIndexChanged += (_, _) => { Esc.Qualidade = combo.SelectedIndex; Atualizar(); };
        lista.Controls.Add(combo);

        lista.Controls.Add(Titulo("Áudio da live"));
        if (OpcoesAudio.Count == 0) lista.Controls.Add(Texto("Nenhum áudio encontrado. Ligue o headset e analise de novo.", Amarelo));
        if (OpcoesAudio.All(o => o.Nome != Esc.Audio)) Esc.Audio = OpcoesAudio.FirstOrDefault()?.Nome;
        foreach (var o in OpcoesAudio)
        {
            var r = new RadioButton
            {
                AutoSize = true, Checked = o.Nome == Esc.Audio, ForeColor = o.AudioDoComputador ? Cinza : Color.White, Font = new Font("Segoe UI", 11f),
                Text = o.AudioDoComputador ? $"{o.Nome}   (saída e microfone padrão do Windows; sem headset, cuidado com eco)"
                     : o.Nome + (o.TemMicrofone ? "" : "   (sem microfone próprio)"),
            };
            r.CheckedChanged += (_, _) => { if (r.Checked) { Esc.Audio = o.Nome; Atualizar(); } };
            lista.Controls.Add(r);
        }

        mensagens.Margin = new Padding(0, 16, 0, 0);
        lista.Controls.Add(mensagens);
        _proximo.Text = "Próximo  ▶";
        Atualizar();
        _conteudo.Controls.Add(lista);
    }

    private static Control LinhaPlataforma(string nome, Func<bool> marcado, Action<bool> marcar, Func<string> chave, Action<string> definirChave,
        (string Rotulo, Func<string> Ler, Action<string> Gravar)? servidor, Action mudou, (string Rotulo, Func<string> Ler, Action<string> Gravar)? apelido = null,
        (Func<bool> Ler, Action<bool> Gravar)? conta = null)
    {
        var p = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Margin = new Padding(0, 6, 0, 2), MaximumSize = new Size(840, 0) };
        var chk = new CheckBox { Text = nome == "Outra" ? "Outra plataforma" : nome, AutoSize = false, Width = 185, Height = 30, Checked = marcado(), Font = new Font("Segoe UI", 11.5f, FontStyle.Bold) };
        var txt = Campo_("Chave de transmissão", chave(), 300, senha: true);
        var ver = new CheckBox { Text = "mostrar", AutoSize = true, ForeColor = Cinza, Margin = new Padding(6, 6, 0, 0) };
        ver.CheckedChanged += (_, _) => txt.UseSystemPasswordChar = !ver.Checked;
        txt.TextChanged += (_, _) => { definirChave(txt.Text); mudou(); };
        p.Controls.Add(chk);
        RadioButton? pelaConta = null, pelaChave = null; Label? dica = null;
        if (conta is { } ct)
        {
            pelaConta = new RadioButton { Text = "Conectar a conta no OBS (recomendado)", AutoSize = true, Checked = ct.Ler(), Font = new Font("Segoe UI", 10.5f), Margin = new Padding(3, 5, 12, 0) };
            pelaChave = new RadioButton { Text = "Usar a chave", AutoSize = true, Checked = !ct.Ler(), Font = new Font("Segoe UI", 10.5f), Margin = new Padding(3, 5, 0, 0) };
            dica = Texto("Você entra na sua conta dentro do OBS, uma vez. A live encerra sozinha ao parar no OBS.", Cinza, 9.5f);
            dica.Margin = new Padding(194, 2, 0, 0);
            txt.Margin = new Padding(194, 4, 3, 0);
            p.Controls.AddRange([pelaConta, pelaChave, dica]);
            p.SetFlowBreak(pelaChave, true); p.SetFlowBreak(dica, true);
        }
        p.Controls.AddRange([txt, ver]);

        // nome e servidor (quando existem): cada um na sua linha, alinhados com o campo da chave,
        // e só aparecem com a plataforma marcada
        var linhas = new List<Control>();
        Control anterior = ver;
        foreach (var (x, ehServidor) in new[] { (apelido, false), (servidor, true) })
        {
            if (x is not { } c) continue;
            var t = Campo_(c.Rotulo, c.Ler(), ehServidor ? 470 : 300);
            p.SetFlowBreak(anterior, true);
            t.Margin = new Padding(194, 4, 3, 0);
            t.TextChanged += (_, _) => { c.Gravar(t.Text); mudou(); };
            p.Controls.Add(t); linhas.Add(t); anterior = t;
        }
        void Habilitar()
        {
            txt.Enabled = ver.Visible = chk.Checked;
            if (pelaConta is not null)
            {
                pelaConta.Visible = pelaChave!.Visible = chk.Checked;
                dica!.Visible = chk.Checked && pelaConta.Checked;
                txt.Visible = ver.Visible = chk.Checked && !pelaConta.Checked;
            }
            foreach (var c in linhas) c.Visible = chk.Checked;
        }
        chk.CheckedChanged += (_, _) => { marcar(chk.Checked); Habilitar(); mudou(); };
        if (pelaConta is not null) pelaConta.CheckedChanged += (_, _) => { conta!.Value.Gravar(pelaConta.Checked); Habilitar(); mudou(); };
        Habilitar();
        return p;
    }

    // ================= 3) Resumo =================
    private PlanoLive? _plano;
    private IReadOnlyList<Checagem> _checagens = [];

    /// <summary>Trocável nos testes.</summary>
    internal Func<string?, bool> TemPlugin = pasta => LeitorComputador.TemPluginMultiRtmp(pasta);
    private bool _faltaPlugin;

    private async Task InstalarPlugin(Button botao)
    {
        void Avisar(string t) => MessageBox.Show(this, t, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        static bool ObsAberto() => System.Diagnostics.Process.GetProcessesByName("obs64").Length > 0;
        if (ObsAberto()) { Avisar("Feche o OBS (Arquivo > Sair) e clique de novo."); return; }
        botao.Enabled = _proximo.Enabled = false; botao.Text = "Procurando…";
        try
        {
            var plugin = new InstaladorPlugin();
            var p = await plugin.ProcurarAsync();
            if (MessageBox.Show(this, $"Baixar e abrir o instalador do plugin Multiple RTMP?\n\nArquivo: {p.Arquivo}\nVersão: {p.Versao}  ·  {p.Tamanho}\nOrigem: github.com/sorayuki/obs-multi-rtmp (o autor do plugin)\n\n"
                    + "Na janela que abrir, não mude a pasta: clique em Install e, no fim, em Close. O Windows pode pedir uma confirmação antes.",
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            botao.Text = "Baixando…";
            var arquivo = await plugin.BaixarAsync(p, Path.Combine(Path.GetTempPath(), "WABEST Live Pronta"));
            if (ObsAberto()) { Avisar("O OBS foi aberto. Feche o OBS (Arquivo > Sair) e clique de novo."); return; }
            botao.Text = "Instalando…";
            using (var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(arquivo) { UseShellExecute = true }))
                if (proc is not null) await proc.WaitForExitAsync();
            if (IsDisposed) return;
            if (TemPlugin(Diag?.Obs.Pasta)) MessageBox.Show(this, "Pronto: o plugin Multiple RTMP está instalado.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            else Avisar("Ainda não encontrei o plugin. Se o instalador continua aberto, termine e clique em Verificar de novo.");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Avisar("O Windows não abriu o instalador: ele foi cancelado ou bloqueado pela proteção do Windows. Não desligue a proteção por causa disso. Sem o plugin, dá para fazer a live em uma plataforma.");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { Avisar("Não consegui baixar o plugin. Confira a internet e tente de novo, ou use Abrir a página do plugin."); }
        catch (Exception e) { Avisar(e.Message); }
        finally { if (!IsDisposed && _passo == 2) IrPara(2); }
    }

    private void MontarResumo()
    {
        var lista = Pilha();
        lista.Controls.Add(Titulo("Resumo antes de configurar"));
        try
        {
            var placa = Diag?.MelhorPlaca;
            _plano = PlanejadorLive.Planejar(Esc.Destinos(), RegrasEscolhas.Qualidades[Esc.Qualidade], placa, Ver?.PcForte == true, Diag?.UploadMbps, Diag?.Obs.Versao);
        }
        catch (Exception e) { lista.Controls.Add(Texto(e.Message, Vermelho)); _conteudo.Controls.Add(lista); _proximo.Enabled = false; return; }

        var p = _plano;
        lista.Controls.Add(Texto($"Saída principal do OBS: {p.Principal.NomeExibido}{(p.Principal.PelaConta ? (ContaConectada ? " (conta já conectada)" : " (você conecta a conta no OBS depois de configurar)") : "")}", Color.White, 11f, FontStyle.Bold));
        if (p.Adicionais.Count > 0) lista.Controls.Add(Texto($"Junto, pelo plugin Multiple RTMP: {string.Join(", ", p.Adicionais.Select(a => a.NomeExibido))}", Color.White, 11f));
        _faltaPlugin = p.Adicionais.Count > 0 && !TemPlugin(Diag?.Obs.Pasta);
        if (_faltaPlugin)
        {
            lista.Controls.Add(Texto($"✖  Falta instalar o plugin Multiple RTMP. Sem ele, a live vai só para {p.Principal.NomeExibido}.", Vermelho, 11f, FontStyle.Bold));
            lista.Controls.Add(Texto("O programa baixa o instalador da página oficial do autor, confere o arquivo e abre para você. Se preferir, baixe pela página. Use a versão mais nova do OBS: o plugin acompanha as versões recentes.", Color.White));
            var instalar = Botao("Baixar e instalar", true);
            instalar.Click += async (_, _) => await InstalarPlugin(instalar);
            var baixar = Botao("Abrir a página do plugin", false); baixar.Width = 240;
            baixar.Click += (_, _) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(LeitorComputador.PaginaPluginMultiRtmp) { UseShellExecute = true });
            var denovo = Botao("Verificar de novo", false);
            denovo.Click += (_, _) => IrPara(2);
            var linha = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 4, 0, 6) };
            linha.Controls.AddRange([instalar, baixar, denovo]);
            lista.Controls.Add(linha);
        }
        lista.Controls.Add(Texto($"Vídeo: {p.Altura}p {p.Qps} qps  ·  {(p.CodificacaoPrincipal.Av1 ? "AV1" : "H.264")} {p.CodificacaoPrincipal.Kbps:N0} kbps"
            + (p.CodificacaoCompartilhada is { } c ? $"  ·  outras plataformas em H.264 {c.Kbps:N0} kbps" : ""), Cinza));
        lista.Controls.Add(Texto($"O vídeo é codificado {(p.Codificacoes == 1 ? "uma vez só e vai igual para todas" : "duas vezes: AV1 para o YouTube e H.264 para as outras")}.", Cinza));
        var audio = OpcoesAudio.FirstOrDefault(o => o.Nome == Esc.Audio);
        lista.Controls.Add(Texto($"Áudio: {audio?.Nome ?? "não escolhido"}", Color.White, 11f));

        lista.Controls.Add(Titulo("Cenas"));
        var temProprias = GeradorCenasObs.TemCenasProprias(_pastaObsTeste ?? GeradorPerfilObs.PastaObsPadrao);
        Esc.UsarCenasProntas ??= !temProprias;
        var usarCenas = new CheckBox
        {
            AutoSize = true, Checked = Esc.UsarCenasProntas == true, Font = new Font("Segoe UI", 11f),
            Text = $"Criar cenas prontas: {string.Join(", ", GeradorCenasObs.Cenas)}",
        };
        usarCenas.CheckedChanged += (_, _) => { Esc.UsarCenasProntas = usarCenas.Checked; IrPara(2); };
        lista.Controls.Add(usarCenas);
        lista.Controls.Add(Texto(temProprias
            ? "Você já tem cenas suas no OBS: deixe desmarcado para continuar com elas (o áudio delas não é alterado). Se marcar, as cenas novas ficam numa coleção separada e as suas continuam guardadas."
            : "O OBS ainda não tem cenas montadas. As cenas prontas já vêm com o áudio do PC e o microfone escolhidos.", Cinza, 9.5f));
        if (Esc.UsarCenasProntas == true)
        {
            var previas = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 6, 0, 2) };
            for (var i = 0; i < GeradorCenasObs.Cenas.Length; i++)
            {
                var cartao = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, Margin = new Padding(0, 0, 8, 0) };
                cartao.Controls.Add(new PictureBox { Image = PackOverlays.Miniatura(GeradorCenasObs.Cenas[i], Esc.CameraNoJogo), SizeMode = PictureBoxSizeMode.Zoom, Width = 158, Height = 89, Margin = new Padding(0) });
                cartao.Controls.Add(Texto(GeradorCenasObs.Cenas[i], Color.White, 9f));
                previas.Controls.Add(cartao);
            }
            lista.Controls.Add(previas);
            var posicoes = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 4, 0, 2) };
            posicoes.Controls.Add(Texto("Câmera no Gameplay:", Color.White, 10.5f, FontStyle.Bold));
            foreach (var (pos, nome) in new[] { (PosicaoCamera.CentroDeBaixo, "Centro de baixo (menor)"), (PosicaoCamera.CantoEsquerdo, "Canto esquerdo de baixo (maior)") })
            {
                var r = new RadioButton { Text = nome, AutoSize = true, Checked = Esc.CameraNoJogo == pos, Font = new Font("Segoe UI", 10.5f), Margin = new Padding(14, 2, 0, 0) };
                r.CheckedChanged += (_, _) =>
                {
                    if (!r.Checked) return;
                    Esc.CameraNoJogo = pos;
                    ((PictureBox)previas.Controls[2].Controls[0]).Image = PackOverlays.Miniatura(GeradorCenasObs.Cenas[2], pos);
                };
                posicoes.Controls.Add(r);
            }
            lista.Controls.Add(posicoes);
            lista.Controls.Add(Texto("Câmera, jogo e chat são exemplos. Os textos podem ser editados no OBS. O microfone só vai ao ar no Bate-papo e no Gameplay.", Cinza, 9.5f));
        }

        lista.Controls.Add(Titulo("Checagens antes da live"));
        _checagens = Diag is null ? [] : RegrasChecagens.Avaliar(LeitorSituacao.Ler(Diag.Rede));
        foreach (var ch in _checagens)
            lista.Controls.Add(Texto($"{(ch.Gravidade == Gravidade.Ok ? "✔" : ch.Gravidade == Gravidade.Aviso ? "!" : "✖")}  {ch.Mensagem}",
                ch.Gravidade switch { Gravidade.Ok => Verde, Gravidade.Aviso => Amarelo, _ => Vermelho }));

        var avisos = p.Avisos.ToList();
        if (avisos.Count > 0)
        {
            lista.Controls.Add(Titulo("Atenção"));
            foreach (var a in avisos) lista.Controls.Add(Texto("• " + a, Amarelo));
        }

        lista.Controls.Add(Titulo("O que vai acontecer ao clicar em Configurar"));
        foreach (var t in new[]
        {
            $"Um perfil NOVO \"{GeradorPerfilObs.NomePerfil}\" é criado no OBS e passa a ser o perfil ativo. Os seus perfis atuais não são alterados.",
            "Chave, qualidade, pasta de gravação e conta conectada ficam dentro de cada perfil: no perfil novo, as antigas não aparecem, mas continuam guardadas no seu. Para voltar, use o menu Perfil do OBS ou o botão deste programa.",
            "Se o perfil do programa já existir, a versão anterior é guardada como cópia.",
            Esc.UsarCenasProntas == true ? $"Uma coleção de cenas NOVA \"{GeradorCenasObs.NomeColecao}\" é criada e passa a ser a ativa. As suas coleções atuais ficam guardadas no OBS (menu Coleção de cenas)." : "As cenas do OBS continuam as mesmas.",
            _semAudioWindows ? "O áudio do Windows NÃO é alterado (modo de teste); o OBS usa o áudio escolhido." : audio is { AudioDoComputador: false } ? $"O {audio.Nome} vira o som e o microfone padrão do Windows, com os ajustes de primeira vez (48.000 Hz, sem modo exclusivo, sem \"Escutar\")." : "O som e o microfone padrão do Windows continuam como estão.",
        }) lista.Controls.Add(Texto("• " + t, Cinza));

        _proximo.Text = "✔  Configurar";
        _proximo.Enabled = _checagens.All(x => x.Gravidade != Gravidade.Impede);
        _conteudo.Controls.Add(lista);
    }

    private void CriarPerfil()
    {
        if (_plano is null) return;
        var destino = _pastaObsTeste ?? GeradorPerfilObs.PastaObsPadrao;
        if (MessageBox.Show(this, $"Criar o perfil \"{GeradorPerfilObs.NomePerfil}\" no OBS{(_pastaObsTeste is null ? "" : $" (MODO DE TESTE: {destino})")} e ajustar o áudio escolhido?{(_faltaPlugin ? $"\n\nATENÇÃO: sem o plugin Multiple RTMP, a live vai só para {_plano.Principal.NomeExibido}." : "")}",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

        var log = new StringBuilder();
        try
        {
            if (LeitorSituacao.Ler(Diag!.Rede).ObsAberto) throw new InvalidOperationException("O OBS foi aberto. Feche o OBS (Arquivo > Sair) e clique de novo.");
            var pasta = GeradorPerfilObs.Gerar(_plano, destino);
            log.AppendLine($"✔ Perfil criado: {pasta}");
            var cenas = Esc.UsarCenasProntas == true;
            if (cenas)
            {
                PackOverlays.Criar(destino);
                var arq = GeradorCenasObs.Gerar(destino, _plano.Altura * 16 / 9, _plano.Altura, AudioCenas.De(OpcoesAudio.FirstOrDefault(o => o.Nome == Esc.Audio)), camera: Esc.CameraNoJogo);
                log.AppendLine($"✔ Cenas criadas ({string.Join(", ", GeradorCenasObs.Cenas)}): {arq}");
            }
            GeradorPerfilObs.Ativar(destino, ativarCenas: cenas);
            log.AppendLine(cenas ? "✔ Perfil e cenas ativados no OBS" : "✔ Perfil ativado no OBS (as suas cenas continuam as mesmas)");
            if (OpcoesAudio.FirstOrDefault(o => o.Nome == Esc.Audio) is { AudioDoComputador: false } a && !_semAudioWindows)
            {
                foreach (var m in AjustesAudio.Aplicar(a.Saida, "fone")) log.AppendLine($"✔ {m}");
                if (a.Entrada is not null) foreach (var m in AjustesAudio.Aplicar(a.Entrada, "microfone")) log.AppendLine($"✔ {m}");
                AjustesAudio.DefinirPadrao(a.Saida); if (a.Entrada is not null) AjustesAudio.DefinirPadrao(a.Entrada);
                log.AppendLine($"✔ {a.Nome} como som e microfone padrão do Windows");
            }
            if (GeradorPerfilObs.PerfilAnterior(destino) is { } antigo)
                log.AppendLine().AppendLine($"O seu perfil \"{antigo}\" continua guardado. Para voltar a ele: menu Perfil do OBS, ou o botão na próxima tela.");
            log.AppendLine().AppendLine("Próximo passo: o teste de 2 minutos (a próxima tela explica).");
            MessageBox.Show(this, log.ToString(), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            ConfiguradoEm = DateTime.Now; Relatorio = null;
            IrPara(3);
        }
        catch (Exception e)
        {
            MessageBox.Show(this, log + Environment.NewLine + "✖ " + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    // ================= 4) Teste de 2 minutos =================
    internal DateTime? ConfiguradoEm;
    internal RelatorioTeste? Relatorio;

    private bool ContaConectada => GeradorPerfilObs.ContaYouTubeConectada(_pastaObsTeste ?? GeradorPerfilObs.PastaObsPadrao);

    private void MontarTeste()
    {
        var conta = Esc.YouTube && Esc.YouTubePelaConta;
        var lista = Pilha();
        lista.Controls.Add(Titulo("Teste de 2 minutos"));
        foreach (var (n, t) in new[]
        {
            ("1", "Abra o OBS. O perfil \"WABEST Live Pronta\" já está ativo."
                + (conta && !ContaConectada ? " Só na primeira vez: em Configurações > Transmissão, clique em Conectar conta, entre no YouTube, escolha o canal certo e clique em OK." : "")),
            ("2", (Esc.UsarCenasProntas == true ? "Abra o jogo e escolha a cena Gameplay no OBS" : "Abra o jogo e deixe a cena do jogo no ar") + ", como numa live de verdade. No Mixer de áudio, confira se o som do PC não está no mudo."
                + (Esc.UsarCenasProntas == true ? " Se o jogo não aparecer: dois cliques em Captura de jogo > Modo > Capturar janela específica, e escolha o jogo; ou ligue o olhinho da Captura de tela." : "")),
            ("3", (conta
                    ? "Clique em Gerenciar transmissão, dê um título, escolha Privada para o teste, deixe Agendar para mais tarde desmarcado e clique em Criar e iniciar transmissão."
                    : "Clique em Iniciar transmissão." + (Esc.YouTube ? " Para não aparecer ao vivo, no YouTube crie antes uma live Privada." : "")) + " Outra opção é Iniciar gravação, que testa só o PC (sem a internet)."
                + (Esc.Twitch ? " Na Twitch, a chave com ?bandwidthtest=true no final faz um teste que não aparece no canal; depois, tire esse final para a live de verdade." : "")),
            ("4", "Espere pelo menos 2 minutos e clique em Parar (a transmissão e, se estiver gravando, a gravação)."),
            ("5", "Volte aqui e clique em Ver resultado. O OBS pode continuar aberto."),
        }) lista.Controls.Add(Texto($"{n}.  {t}", Color.White, 10.5f));

        if (Esc.UsarCenasProntas == true)
            lista.Controls.Add(Texto("Cenas prontas: dois cliques em Câmera para escolher a sua (sem câmera, desligue o olhinho de Câmera e de Moldura da câmera). "
                + "Dois cliques em Chat para colar o endereço do chat em janela separada"
                + (Esc.Twitch ? "; na Twitch é twitch.tv/popout/SEU_CANAL/chat" : "") + (Esc.YouTube ? "; no YouTube ele muda a cada live" : "") + ".", Cinza, 9.5f));
        if (Esc.QuantasPlataformas > 1)
            lista.Controls.Add(Texto($"Todas juntas: confira no menu Perfil se \"WABEST Live Pronta\" está marcado e use só o painel Controles do OBS ({(conta ? "Gerenciar transmissão para começar e Interromper transmissão para parar" : "Iniciar transmissão")}). Ele liga e desliga todas as plataformas de uma vez. "
                + "O botão Iniciar do painel do plugin liga só aquela plataforma.", Color.White, 10.5f, FontStyle.Bold));
        if (Esc.YouTube)
            lista.Controls.Add(Texto((conta
                    ? "YouTube: faça o passo Gerenciar transmissão antes de cada live. Ao parar no OBS, a live encerra sozinha no YouTube em cerca de 1 minuto; confira no YouTube Studio na primeira vez. "
                    : "YouTube: pela chave, o OBS não mostra Gerenciar transmissão nem o chat, e a live pode continuar aberta depois de parar no OBS: confira e encerre no YouTube Studio. Para encerrar sozinha, volte às Escolhas e use Conectar a conta. ")
                + "O canal precisa ter a transmissão ao vivo liberada em youtube.com/features (na primeira vez pode levar até 24 horas).", Cinza, 9.5f));

        var ver = Botao("▶  Ver resultado", true); ver.Width = 220; ver.Margin = new Padding(0, 12, 0, 8);
        ver.Click += (_, _) =>
        {
            var pastaObs = _pastaObsTeste ?? GeradorPerfilObs.PastaObsPadrao;
            var log = LeitorLogObs.LogMaisRecente(pastaObs, ConfiguradoEm);
            Relatorio = RegrasTeste.Avaliar(log is null ? null : LeitorLogObs.UltimaSessao(LeitorLogObs.LerLinhas(log)), Math.Max(0, Esc.Qualidade), Math.Max(0, Esc.QuantasPlataformas - 1));
            IrPara(3);
        };
        lista.Controls.Add(ver);

        if (Relatorio is { } r)
        {
            var cor = r.Resultado switch { ResultadoTeste.Aprovado => Verde, ResultadoTeste.Reprovado => Vermelho, _ => Amarelo };
            var titulo = Texto((r.Resultado == ResultadoTeste.Aprovado ? "✔  " : r.Resultado == ResultadoTeste.Reprovado ? "✖  " : "!  ") + r.Titulo, cor, 14f, FontStyle.Bold);
            titulo.Margin = new Padding(0, 10, 0, 4);
            lista.Controls.Add(titulo);
            if (r.Duracao > TimeSpan.Zero)
                lista.Controls.Add(Texto($"Duração do teste: {(int)r.Duracao.TotalMinutes} min {r.Duracao.Seconds} s  ·  limite: menos de 1% de perda em cada tipo", Cinza, 9.5f));
            foreach (var l in r.Linhas)
                lista.Controls.Add(Texto($"{(!l.Medido ? "–" : l.Ok ? "✔" : "✖")}  {l.Tipo}: {l.Explicacao}", !l.Medido ? Cinza : l.Ok ? Verde : Vermelho, 10.5f));
            if (r.Sugestoes.Count > 0) lista.Controls.Add(Titulo(r.Resultado == ResultadoTeste.Reprovado ? "O que ajustar" : "Observação"));
            foreach (var s in r.Sugestoes) lista.Controls.Add(Texto("• " + s, Color.White));
            if (r.QualidadeSugerida is { } q)
            {
                var descer = Botao($"Descer para {RegrasEscolhas.Qualidades[q]}", false); descer.Width = 380; descer.Margin = new Padding(0, 12, 0, 0);
                descer.Click += (_, _) => { Esc.Qualidade = q; Relatorio = null; IrPara(2); };
                lista.Controls.Add(descer);
                lista.Controls.Add(Texto("Volta ao resumo com a nova qualidade; clique em Configurar e faça o teste de novo.", Cinza, 9.5f));
            }
        }
        MostrarVoltarPerfil(lista);
        _proximo.Text = "Concluir";
        _proximo.Enabled = true;
        _conteudo.Controls.Add(lista);
    }

    private void MostrarVoltarPerfil(FlowLayoutPanel lista)
    {
        var pastaObs = _pastaObsTeste ?? GeradorPerfilObs.PastaObsPadrao;
        if (GeradorPerfilObs.PerfilAnterior(pastaObs) is not { } antigo) return;
        var b = Botao($"↩  Voltar ao meu perfil \"{antigo}\"", false); b.AutoSize = true; b.Margin = new Padding(0, 22, 0, 0);
        b.Click += (_, _) =>
        {
            try
            {
                if (System.Diagnostics.Process.GetProcessesByName("obs64").Length > 0) throw new InvalidOperationException("Feche o OBS (Arquivo > Sair) e clique de novo.");
                var nome = GeradorPerfilObs.VoltarAoAnterior(pastaObs);
                MessageBox.Show(this, $"Pronto: o OBS vai abrir com o seu perfil \"{nome}\". O perfil do programa continua no menu Perfil, se quiser usar depois.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                IrPara(_passo);
            }
            catch (Exception e) { MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        };
        lista.Controls.Add(b);
        lista.Controls.Add(Texto("Volta o OBS para as suas configurações de antes. Nada é apagado.", Cinza, 9.5f));
    }

    // ================= peças visuais =================
    private FlowLayoutPanel Pilha() => new()
    {
        FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Dock = DockStyle.Top,
        MaximumSize = new Size(Math.Max(600, _conteudo.ClientSize.Width - 50), 0),
    };

    private static Label Rotulo(string t, int x, int y, float tam, FontStyle s, Color cor) =>
        new() { Text = t, AutoSize = true, Location = new Point(x, y), ForeColor = cor, BackColor = Color.Transparent, Font = new Font("Segoe UI", tam, s) };

    private static Label Titulo(string t) => new()
    {
        Text = t, AutoSize = true, ForeColor = Color.White, Font = new Font("Segoe UI", 13f, FontStyle.Bold), Margin = new Padding(0, 14, 0, 4),
    };

    private static Label Texto(string t, Color cor, float tam = 10f, FontStyle s = FontStyle.Regular) => new()
    {
        Text = t, AutoSize = true, ForeColor = cor, Font = new Font("Segoe UI", tam, s), MaximumSize = new Size(840, 0), Margin = new Padding(0, 2, 0, 2),
    };

    private static TextBox Campo_(string dica, string valor, int largura, bool senha = false) => new()
    {
        PlaceholderText = dica, Text = valor, Width = largura, UseSystemPasswordChar = senha, BackColor = Campo, ForeColor = Color.White,
        BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(3, 4, 3, 0), Font = new Font("Segoe UI", 10.5f),
    };

    private static Button Botao(string t, bool principal)
    {
        var b = new Button
        {
            Text = t, Size = new Size(190, 40), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
            BackColor = principal ? Amarelo : Azul, ForeColor = principal ? Navy : Color.White,
            Font = new Font("Segoe UI", 11f, principal ? FontStyle.Bold : FontStyle.Regular),
        };
        b.FlatAppearance.BorderColor = Amarelo; b.FlatAppearance.BorderSize = principal ? 0 : 1;
        b.EnabledChanged += (_, _) => b.BackColor = b.Enabled ? (principal ? Amarelo : Azul) : Color.FromArgb(70, 85, 105);
        return b;
    }
}
