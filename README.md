# Camada Audio

Aplicativo desktop para Windows, com WPF/.NET 11 e NAudio 2.2.1 (MIT). O projeto permanece isolado nesta pasta.

## Etapa atual: 8 de 8 (plano concluído)

A captura do microfone alimenta dois barramentos WASAPI independentes:

- **Monitor**: saída local para fones/caixas.
- **Transmissão**: saída selecionável, recomendada para um cabo de áudio virtual que apareça como microfone em outros programas.

Cada barramento tem dispositivo de saída, roteamento do microfone, volume mestre, mute e medidor próprios. O canal pode enviar para um, ambos ou nenhum. É possível alterar roteamento, mute e volumes enquanto o motor está ativo. Para trocar os dispositivos, pare o motor primeiro. O motor só captura quando iniciado pelo usuário.

### Áudio do sistema (loopback)

Além do microfone, o motor pode capturar **o que toca no PC** via WASAPI loopback e misturá-lo no mesmo mix antes dos barramentos. Ative **"Capturar o que toca no PC"** na seção *Áudio do sistema* do card do microfone, escolha o dispositivo de saída a ser capturado (padrão: saída do Monitor) e ajuste o volume do sistema. O loopback entra no mix junto com a voz e é roteado para os barramentos conforme o roteamento de cada um.

O Windows não expõe API pública para capturar áudio de um processo específico (ex.: só o Spotify); o loopback captura **todo** o áudio reproduzido no dispositivo de saída escolhido. Apps que usam áudio exclusivo não aparecem no loopback. O dispositivo de loopback precisa existir ao iniciar o motor — a troca de dispositivos continua exigindo parar o motor.

O processamento do mix (ganho de entrada, ganho do sistema, soma mic+loopback) usa buffers float32; o medidor mede o pico do mix resultante após os controles do barramento. Não há mixer de vários canais com efeitos por fonte além do microfone e do loopback nesta etapa.

### Voz e efeitos (pipeline modular)

A view **Voz e efeitos** aplica um pipeline em tempo real **somente na voz** (microfone), antes da soma com o loopback e do envio aos barramentos. A ordem é: **Noise Gate → Compressor → EQ (graves/medios/agudos) → PAN**. Todos os módulos podem ser ligados/desligados individualmente e os parâmetros são aplicados ao vivo enquanto o motor roda.

- **Gate**: limiar de -80 a 0 dB com histerese e suavização de ataque/release (reduz ruído de fundo quando você não fala).
- **Compressor**: limiar de -60 a 0 dB e taxa de 1:1 a 12:1 com ataque/release (controla picos da voz).
- **EQ**: três bands — shelf de graves (120 Hz), peaking de médios (1 kHz) e shelf de agudos (8 kHz), -12 a +12 dB cada (implementação Biquad RBJ no Core, testada).
- **Pan**: posição constante-potência no estéreo (-1 esquerda a +1 direita); em fonte mono não altera nada.

Os processadores são puros (float em buffer, sem dependência de WASAPI) e vivem em `CamadaAudio.Core/VoiceEffects.cs`, com 19 testes cobrindo ganhos, estabilidade e ordem da cadeia.

### Perfis e atalhos globais

A view **Perfis** guarda a configuração completa da mesa (entrada/saídas, volumes, mute, roteamento, áudio do sistema e todos os efeitos de voz) em um banco **SQLite** (`perfil.db` no `%LocalAppData%\CamadaAudio`). Dê um nome e clique em **Salvar**; **Carregar** restaura o perfil (exige o motor parado, pois troca dispositivos) e **Excluir** remove. Salvar funciona com o motor ligado e captura os valores ao vivo.

O campo **Hotkey** da biblioteca registra atalhos globais (`RegisterHotKey` do Windows): digite algo como `Ctrl+Shift+F5`, `Alt+Z` ou `Ctrl+F1` e o som dispara de qualquer aplicativo com o Camada Audio em segundo plano. Regras:

- É obrigatório pelo menos um modificador (`Ctrl`, `Alt`, `Shift` ou `Win`) — teclas simples não são capturadas.
- Teclas aceitas: `A-Z`, `0-9` e `F1-F24`; o texto é interpretado a cada alteração no campo.
- Se outro aplicativo já usar a mesma combinação, o registro falha e um aviso é exibido (o som continua tocando pela interface).

## Usar transmissão como microfone em apps

Uma opção gratuita é o **VB-CABLE** da VB-Audio, distribuído como donationware. Baixe do [site oficial](https://vb-audio.com/Cable/), extraia o arquivo e execute o instalador como administrador; o fabricante pede reinicialização após instalar. O driver cria dois endpoints: `CABLE Input` (reprodução) e `CABLE Output` (gravação). Veja também a [documentação oficial](https://vb-audio.com/Voicemeeter/Voicemeeter_UserManual.pdf) para os nomes e o fluxo entre os dois endpoints.

1. No Camada Audio, escolha seu microfone físico como entrada.
2. Marque **Roteado** em Transmissão e selecione `CABLE Input` como saída.
3. Se quiser se ouvir, mantenha Monitor roteado para seus fones/caixas. Use fones para reduzir realimentação.
4. No Discord, jogo ou programa, selecione `CABLE Output` como microfone.
5. Não selecione `CABLE Input` como saída de Monitor, pois o endpoint de reprodução é o destino do áudio transmitido.

VB-CABLE é um driver de terceiros. Sua instalação exige privilégio de administrador e reinicialização do Windows; o Camada Audio não o instala nem altera os padrões do sistema.

## Limitações desta etapa

- WASAPI compartilhado com período solicitado de 60 ms; latência efetiva depende de hardware, driver e Windows.
- O ganho de entrada, o ganho do sistema e o medidor são calculados para PCM 16-bit e IEEE float 32-bit. Outros formatos passam pelo caminho de áudio sem ganho digital adicional ou leitura de pico.
- Erros de captura e saída são apresentados, mas a reconexão automática após desconexão ainda não existe.
- O loopback captura o dispositivo de saída inteiro (não há filtro por processo) e é criado na inicialização do motor.
- Mute/volume podem parar ou atenuar o sinal no barramento; gate, compressor, EQ e PAN existem na voz (view Voz e efeitos), mas ainda não há SOLO, efeitos por barramento nem por fonte do soundboard.
- Atalhos globais dependem do `RegisterHotKey` (falham em combinações já usadas por outro app) e são digitados como texto, não por gravação de tecla.
- Executável e instalador **não são assinados com certificado**: o SmartScreen pode mostrar "Aplicativo não reconhecido" na primeira execução (escolha "Mais informações → Executar mesmo assim"). A assinatura fica para publicação oficial.

## Plano técnico

1. Estrutura WPF, identidade visual e shell da mesa (concluída).
2. Enumerar dispositivos WASAPI e implementar captura/reprodução real de microfone (concluída).
3. Barramentos Monitor e Transmissão com volumes, mute, medidores, saídas e roteamento independentes (concluída).
4. Soundboard e reprodução simultânea com destinos e volumes por som (concluída).
5. Captura do áudio do sistema via WASAPI loopback, sem dependência de API interna do Spotify (concluída; captura por processo específico não existe em API pública do Windows — ver seção acima).
6. Pipeline de voz e processadores modulares (gate, compressor, EQ, PAN) — concluída; processadores puros no Core com testes, view "Voz e efeitos".
7. Perfis e persistência SQLite; atalhos globais — concluída; banco `perfil.db` (Microsoft.Data.Sqlite), view Perfis e `RegisterHotKey` por som na biblioteca.
8. Validação, otimização e empacotamento — concluída; gate final (build 0/0 + 84/84 testes + smoke), versão 1.0.0 no assembly, script `scripts/package.ps1` (zip da release) e instalador Inno Setup em `installer/CamadaAudio.iss`.

## Estrutura atual

```text
src/
  CamadaAudio.Core/       Controles e serviços independentes da interface
  CamadaAudio.AudioEngine/ Captura, roteamento e reprodução WASAPI (NAudio)
  CamadaAudio.UI/
    Assets/EyeAnimation/  Animação ASCII embutida (loop infinito, canto da janela)
    Converters/           Conversores de binding WPF
    Hotkeys/              Registro de atalhos globais (RegisterHotKey)
    ViewModels/           Estado e comandos da aplicação (VM + coordinators)
    Views/                Telas WPF, incluindo a biblioteca
    App.xaml              Paleta e estilos globais
    MainWindow.xaml       Shell, navegação e mesa de som
tests/
  CamadaAudio.Tests/      Testes dos serviços e controles do Core
scripts/                  Verificações auxiliares
```

O motor de captura e roteamento vive em `CamadaAudio.AudioEngine` (projeto separado, único consumidor de NAudio). A separação dos demais módulos previstos fica para quando os recursos planejados forem implementados.

## Arquitetura prevista

`CamadaAudio.Core`, `CamadaAudio.AudioEngine`, `CamadaAudio.AudioDevices`, `CamadaAudio.AudioRouting`, `CamadaAudio.Soundboard`, `CamadaAudio.VoiceEffects`, `CamadaAudio.SpotifyCapture`, `CamadaAudio.Profiles`, `CamadaAudio.Settings` e `CamadaAudio.UI`. Os módulos serão separados quando a implementação de cada etapa os justificar, mantendo contratos independentes.

## Compilar

No Windows com .NET 11 SDK: `dotnet build src/CamadaAudio.UI/CamadaAudio.UI.csproj`.

Para gerar um executável auto-contido, execute `powershell -ExecutionPolicy Bypass -File .\build-exe.ps1`. O script publica em `dist/` e copia o aplicativo como `CamadaAudio.exe` para a raiz do projeto. O executável é ignorado pelo Git por exceder o limite de tamanho de arquivo do GitHub; gere-o localmente em cada máquina.

## Empacotamento

- **Release validada (zip)**: `powershell -ExecutionPolicy Bypass -File .\scripts\package.ps1` — roda o gate (build + testes), publica o exe em `dist/` e gera `dist/CamadaAudio-<versão>-win-x64.zip` contendo `CamadaAudio.exe` e este README. Use `-SkipTests` apenas para reempacotar sem revalidar.
- **Instalador**: com o [Inno Setup 6](https://jrsoftware.org/) instalado, `.\scripts\package.ps1 -Installer` também compila `installer/CamadaAudio.iss` → `dist/CamadaAudio-Setup-1.0.0.exe` (instala em `Program Files`, opção de ícone na área de trabalho, execução pós-instalação). O instalador exige administrador; na desinstalação ele **não** remove `%LocalAppData%\CamadaAudio` (perfis e biblioteca ficam).
- **Validação**: o gate de cada etapa é `dotnet build CamadaAudio.slnx` (0 erros/0 avisos) + `dotnet test` + smoke (abrir o exe ~5 s sem crash).
