# Sunrise Duel — versão Unity

Duelo de faroeste. Espere a contagem, aguente o silêncio, e saque no instante
em que o sinal aparecer. O bandido fica mais rápido a cada round.

---

## 1. O projeto já está pronto

Nada a instalar ou configurar. O que já foi feito nesta máquina:

- Unity Hub e Unity **6000.6.2f1** instalados, licença Unity Personal ativa
- Projeto criado em `unity/SunriseDuel`, com os 8 scripts compilando sem erro
- TextMeshPro importado
- `MenuScene` e `GameScene` montadas e registradas em Build Settings
- Executável gerado em `unity/SunriseDuel/Build/Windows/SunriseDuel.exe`

**Para jogar agora:** duplo clique em
`unity/SunriseDuel/Build/Windows/SunriseDuel.exe`.

**Para abrir no Editor** (necessário para apresentar o código):
abra o Unity Hub → **Adicionar → Adicionar projeto do disco** → escolha a pasta
`unity/SunriseDuel`. Depois é só clicar no projeto e abrir a `MenuScene`.

### Refazendo as cenas

Se você bagunçar alguma cena, o menu **Sunrise Duel → Montar cenas** reconstrói
as duas do zero — câmera, cenário, pistoleiros, HUD, sons e botões ligados.
Pode rodar quantas vezes quiser.

### Gerando um executável novo

**File → Build Settings → Build**, ou por linha de comando:

```
"C:\Program Files\Unity\Hub\Editor\6000.6.2f1\Editor\Unity.exe" ^
  -batchmode -nographics -quit ^
  -projectPath "<pasta do projeto>" ^
  -executeMethod SunriseDuelBootstrap.BuildWindows ^
  -logFile build.log
```

---

## 2. Como se joga

| Tecla | O que faz |
|---|---|
| `Espaço` | sacar (também vale clique do mouse ou toque na tela) |
| `M` | liga/desliga o som |

Espere a contagem de 3 segundos. Depois dela vem uma espera **aleatória** —
é ela que impede você de decorar o ritmo. Quando **SAQUE!** aparecer, atire.
Puxar o gatilho antes do sinal entrega o round ao bandido.

Melhor de 5: três rounds vencem o duelo.

---

## 3. Onde está cada item da nota

| Requisito do card | Onde está |
|---|---|
| **Regras** — restringem e definem as ações possíveis | `DuelConfig.cs` (constantes da contagem e do standoff) e `DuelGame.OnFire()`, que decide o round pela **fase** em que a tecla foi apertada: antes do sinal é falta, depois é disputa. |
| **Objetivos** — metas que dão propósito | `DuelConfig.RoundsToWin` / `MaxRounds` (melhor de 5, 3 vencem) e o recorde de reação gravado em `PlayerPrefs` (`DuelGame.ResolveRoutine`). |
| **Desafios** — obstáculos que geram tensão | `DuelConfig.BotReaction` — o bot vai de 520 ms no round 1 até 210 ms no round 5, abaixo do reflexo humano médio (~250 ms). Mais a espera aleatória em `RoundRoutine`, fase `Standoff`. |
| **UI — página inicial com start** | `MenuScene`, montada em `SunriseDuelBuilder.BuildMenuScene()`. Título, regras, objetivo e o botão "Começar o duelo". |
| **Passagem de cena** | `ScreenFade.LoadScene()` — a cortina fecha, `SceneManager.LoadScene("GameScene")` roda, e a cortina abre já na arena. Disparada por `MenuController.StartDuel()`. |
| **Mecânica básica** | `DuelGame.RoundRoutine()` — o loop fechado Intro → Countdown → Standoff → Draw → Resolve, e de volta ao próximo round até alguém fazer 3. |

---

## 4. Como o duelo funciona por dentro

O round inteiro é **uma corrotina** que percorre as fases em ordem. O input do
jogador pode interrompê-la a qualquer momento — e é exatamente em **qual fase**
ele interrompe que o round se decide:

```
Intro (1,5s) → Countdown (3s) → Standoff (0,6–2,6s) → Draw → Resolve
                    ↑                   ↑                ↑
                 falta               falta          disputa válida
```

Na fase `Draw`, dois relógios partem do mesmo instante: o cronômetro do jogador
(`Time.realtimeSinceStartupAsDouble`) e o `WaitForSecondsRealtime` do bot. Quem
chegar primeiro vence. Se o jogador atira, a corrotina é interrompida e o tiro
do bot nunca acontece; se ela chega ao fim da espera, é porque o jogador não
sacou a tempo.

Nenhum arquivo de áudio entra no projeto: todos os sons são gerados por código
em `SfxKit.cs`, amostra por amostra, na inicialização.

---

## 5. Se der problema

| Sintoma | Causa e conserto |
|---|---|
| Quadrados no lugar dos acentos | O atlas da fonte está em modo estático. Selecione a fonte em `Assets/TextMesh Pro/Resources/Fonts & Materials`, e no Inspector mude **Atlas Population Mode** para **Dynamic**. |
| Texto não aparece | Faltam os TMP Essentials: **Window → TextMeshPro → Import TMP Essential Resources**, depois **Montar cenas** de novo. |
| Botão não responde ao clique | Confira se existe um **EventSystem** na cena. O builder cria um; se você apagou, rode **Montar cenas** de novo. |
| `InvalidOperationException` sobre Input | **Edit → Project Settings → Player → Active Input Handling** e escolha **Both**. |
| Sprites esticados ou fora de lugar | **Sunrise Duel → Só reimportar sprites**. Os pivôs precisam estar em Custom. |
| Sem som | Confira se a câmera tem **AudioListener** e se você não apertou `M`. |

---

## 6. Gerando o executável

**File → Build Settings.** As duas cenas já estão listadas, com a `MenuScene`
em primeiro (índice 0) — a ordem importa.

- **Windows**: plataforma `Windows, Mac, Linux` → Build.
- **Navegador**: plataforma `WebGL` → Build. Demora bem mais, e o resultado
  **não abre com duplo clique** — precisa de um servidor. Para testar rápido:
  `python -m http.server` dentro da pasta gerada.

---

## 7. Protótipo em HTML

A pasta acima (`basic game/`) tem a versão original em HTML/CSS/JavaScript,
funcionando, que serviu de protótipo. As silhuetas dos pistoleiros em
`Assets/Sprites` foram exportadas dela. Abre com duplo clique em `index.html` —
serve de plano B se o Unity travar na hora da apresentação.

---

## 8. Duelo em rede local (multiplayer LAN)

No menu agora há dois botões: **Contra o bandido** (o jogo original) e
**Duelo em rede** (dois jogadores, cada um no seu computador, na mesma rede).
Nenhum pacote extra: a rede usa os sockets do próprio .NET.

**Como jogar**

1. Os dois computadores na **mesma rede** (mesmo Wi-Fi ou roteador).
2. Jogador 1: **Duelo em rede → Hospedar partida**. A tela mostra o IP dele.
3. Jogador 2: **Duelo em rede**. A partida do Jogador 1 aparece sozinha na
   lista; é só clicar. Se não aparecer, digite o IP mostrado na tela do
   anfitrião e clique em **Conectar**.
4. Os dois vão para a arena. Mesmas regras: espere o SAQUE!, quem reagir mais
   rápido vence o round, quem sacar antes do sinal perde. Melhor de 5.
   Empate ou ninguém sacar repete o round.
5. No fim, **Duelar de novo** pede revanche: começa quando os dois clicarem.

**Testar num PC só:** gere a build e abra o `.exe` duas vezes (ou uma no
Editor e outra no `.exe`). Uma janela hospeda; na outra, clique na partida
achada ou conecte em `127.0.0.1`.

**Firewall:** na primeira vez que hospedar, o Windows pergunta se o Sunrise
Duel pode usar a rede. Marque **Redes privadas** e permita. Se o convidado não
achar a partida nem pelo IP, é quase sempre o firewall ou a rede marcada como
"Pública" no Windows. Portas usadas: **7777 TCP** (jogo) e **7778 UDP**
(procura automática).

**Justiça do duelo:** cada computador mede a própria reação, do instante em
que o SAQUE! aparece na sua tela até o seu clique. O anfitrião compara os dois
tempos. O atraso da rede não favorece ninguém.

| Arquivo | O que faz |
|---|---|
| `NetLink.cs` | A conexão: TCP para as mensagens, UDP para achar a partida. Sobrevive à troca de cena. |
| `LanLobby.cs` | O lobby do menu (hospedar, lista de partidas, campo de IP). Montado por código; não precisa rodar "Montar cenas". |
| `DuelGame.Net.cs` | O duelo em rede: o anfitrião roda as fases, decide o round e avisa o convidado. |
| `DuelGame.cs` / `MenuController.cs` | Ganharam os ganchos para o modo rede; o modo solo continua igual. |

Não funciona na build **WebGL** (navegador não abre sockets); use a build Windows.
