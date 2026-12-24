<p align="center">
  <img src="docs/logo-wabest-games.png" alt="Logo do canal WABEST GAMES" width="180">
</p>

<h1 align="center">WABEST Live Pronta — para OBS</h1>

Programa gratuito para Windows que deixa o OBS Studio pronto para fazer live no **YouTube**, na **Twitch**, na **Kick** ou em outra plataforma, em uma ou em várias ao mesmo tempo, de acordo com o computador e a internet de quem usa.

Feito para quem está começando, inclusive com PC mais simples. Em PCs mais fortes, ele aproveita a máquina e sugere uma qualidade maior.

> **Situação:** versão de teste. Os 4 passos já funcionam, mas o programa ainda está sendo testado em PCs de verdade e **ainda não tem assinatura digital**: o Windows pode mostrar "O Windows protegeu o computador", e no Windows 11 com o Controle Inteligente de Aplicativos ligado ele não abre. Baixe em [Releases](https://github.com/wabestgames/wabest-live-pronta/releases).

## Como funciona

1. **Diagnóstico:** lê o processador, a memória, a placa de vídeo, a versão do OBS, a conexão (cabo ou Wi-Fi) e mede o upload. Diz com sinceridade até quantas plataformas o PC aguenta ao mesmo tempo e em qual qualidade.
2. **Escolhas:** onde transmitir (com a chave de cada plataforma), a qualidade e o áudio (headset ou o áudio padrão do Windows). Tudo pode ser mudado; o programa só avisa quando uma escolha pode travar a live.
3. **Resumo e configuração:** mostra o que vai acontecer e, com a confirmação da pessoa, cria um perfil **novo** no OBS (e, se ela quiser, um pack com 5 cenas prontas: Live iniciando, Bate-papo, Gameplay, Pausa e Live encerrada), sem apagar nem alterar o que já existia.
4. **Teste de 2 minutos:** lê o resultado no próprio OBS e diz se está tudo certo ou o que ajustar (menos de 1% de perda na renderização, na codificação e na rede).

## Requisitos mínimos

| Item | Mínimo | Recomendado |
| --- | --- | --- |
| Sistema | Windows 10 ou 11, 64 bits | Windows 11 atualizado |
| Processador | 4 núcleos | 6 núcleos ou mais |
| Memória | 8 GB | 16 GB |
| Codificador de vídeo | NVIDIA GTX 1650+, Intel 7ª geração+ ou AMD RX 400+ | NVIDIA RTX ou Intel Arc |
| OBS Studio | versão 30 ou superior | última versão |
| Upload | 5 Mbps | 15 Mbps ou mais |
| Conexão | Wi-Fi 5 GHz com sinal forte | cabo de rede |

## Privacidade

- O programa não envia nenhuma informação pessoal nem do computador para lugar nenhum.
- O único acesso à internet do programa é o **teste de upload**, que envia dados aleatórios ao teste de velocidade da Cloudflare (`speed.cloudflare.com`), só quando a pessoa clica em "Analisar meu PC".
- As chaves de transmissão ficam só no computador da pessoa, gravadas na configuração do próprio OBS. As escolhas salvas para a próxima vez nunca guardam as chaves.

## Para quem quer compilar

Precisa do [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
dotnet test LivePronta.slnx
dotnet run --project src/LivePronta.App
```

## Aviso

OBS, OBS Studio e o logotipo do OBS são marcas registradas da Wizards of OBS LLC. O WABEST Live Pronta é um projeto independente, **sem afiliação nem endosso** do OBS Project.

## Créditos e licença

Uma ideia do canal **WABEST GAMES** ([YouTube](https://www.youtube.com/@wabestgames_oficial) · [Twitch](https://twitch.tv/wabestgames)). Código aberto sob a licença indicada no arquivo `LICENSE`.

A logo do canal WABEST GAMES (`docs/logo-wabest-games.png`) é marca do canal e **não** está coberta pela licença do código.
