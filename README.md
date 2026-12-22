# WABEST Live Pronta — para OBS

Programa gratuito para Windows que deixa o OBS Studio pronto para fazer live no **YouTube**, na **Twitch** e na **Kick**, em uma, duas ou nas três ao mesmo tempo, de acordo com o computador e a internet de quem usa.

Feito para quem está começando, inclusive com PC mais simples. Em PCs mais fortes, ele aproveita a máquina e sugere uma qualidade maior.

> **Situação:** em desenvolvimento. Esta versão é um protótipo que **só faz o diagnóstico**: lê o computador, mede o upload e diz o que o PC aguenta. Ela não abre nem altera o OBS.

## Como vai funcionar

1. **Diagnóstico:** lê o processador, a memória, a placa de vídeo, a versão do OBS, a conexão (cabo ou Wi-Fi) e mede o upload.
2. **Veredito:** diz com sinceridade até quantas plataformas o PC aguenta ao mesmo tempo e em qual qualidade.
3. **Configuração:** a pessoa escolhe onde quer transmitir e o programa cria um perfil novo no OBS, sem apagar o que já existia. Tudo pode ser mudado; o programa só avisa quando uma escolha pode travar a live.
4. **Teste:** 2 minutos de teste e um relatório dizendo se está tudo certo ou o que ajustar.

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
- O único acesso à internet é o **teste de upload**, que envia dados aleatórios ao teste de velocidade da Cloudflare (`speed.cloudflare.com`), só quando a pessoa roda o diagnóstico. Para pular, use `--sem-upload`.
- As chaves de transmissão (quando a configuração existir) ficam só no computador da pessoa, gravadas na configuração do próprio OBS.

## Para quem quer compilar

Precisa do [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
dotnet test LivePronta.slnx
dotnet run --project src/LivePronta.Prototipo
```

## Aviso

OBS, OBS Studio e o logotipo do OBS são marcas registradas da Wizards of OBS LLC. O WABEST Live Pronta é um projeto independente, **sem afiliação nem endosso** do OBS Project.

## Créditos e licença

Uma ideia do canal **WABEST GAMES**. Código aberto sob a licença indicada no arquivo `LICENSE`.
