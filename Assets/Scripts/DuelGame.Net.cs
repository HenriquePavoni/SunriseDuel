using System.Collections;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// O duelo em rede local. Mesmas fases do modo solo:
///
///   Intro -> Countdown (3s) -> Standoff (espera aleatoria) -> Draw -> Resolve
///
/// O ANFITRIAO manda: ele roda o relogio das fases, avisa o convidado de cada
/// mudanca e decide quem ganhou o round. O CONVIDADO so acompanha e informa o
/// proprio tiro.
///
/// Justica: cada computador mede a PROPRIA reacao, do instante em que o SAQUE!
/// apareceu na sua tela ate o seu clique. Assim o atraso da rede nao ajuda nem
/// atrapalha ninguem: o que se compara sao dois tempos de reacao.
///
/// Mensagens (uma linha de texto cada, campos separados por "|"):
///   C->A  READY                         convidado chegou na arena
///   A->C  ROUND|n|vitA|vitC             comeca um round
///   A->C  COUNT                         comeca a contagem de 3 s
///   A->C  DRAW                          o sinal: SAQUE!
///   C->A  SHOT|ms                       tiro do convidado (ms = -1 e saque adiantado)
///   A->C  RESULT|tipo|venc|msA|msC|vitA|vitC   tipo: DRAW, FOUL, TIE, NONE; venc: H, C ou N
///   A->C  OVER|vitA|vitC                fim do duelo
///   ambos AGAIN                         quero revanche
///   ambos BYE                           saí para o menu
/// </summary>
public partial class DuelGame
{
    const float NetGraceMs   = 500f;    // quanto o anfitriao espera o tiro do convidado chegar pela rede
    const float NetNoShotMs  = 5000f;   // ninguem atirou: o round se repete

    bool net, isHost, connectionLost;
    NetLink link;

    // round atual
    bool firedThisRound;

    // so o anfitriao usa
    bool clientReady, decided = true;    // "decidido" ate o primeiro round comecar: nada conta
    float hostShot = -2f, clientShot = -2f;          // -2 = ainda nao atirou, -1 = saque adiantado, >=0 = ms
    Coroutine hostLoop;

    // revanche
    bool iWantAgain, oppWantsAgain;

    const float NotYet = -2f;

    // ------------------------------------------------------------------
    // Entrada no modo rede
    // ------------------------------------------------------------------

    void NetStart()
    {
        net = true;
        link = NetLink.Instance;
        isHost = link.IsHost;
        link.MessageReceived += OnNetMessage;
        link.Disconnected += OnNetDisconnected;

        round = 0;
        playerWins = botWins = 0;
        phase = Phase.Resolve;   // sala de espera: o gatilho ainda nao conta
        RenderHud();
        ShowPrompt(false);

        if (isHost)
        {
            Say("Esperando o oponente", "Ele está entrando na arena...", DuelPalette.Dust);
            if (clientReady) NetStartMatch();
        }
        else
        {
            Say("Conectado", "Esperando o anfitrião começar...", DuelPalette.Dust);
            link.Send("READY");
        }
    }

    void OnDestroy()
    {
        if (link != null)
        {
            link.MessageReceived -= OnNetMessage;
            link.Disconnected -= OnNetDisconnected;
        }
    }

    // ------------------------------------------------------------------
    // Mensagens que chegam
    // ------------------------------------------------------------------

    void OnNetMessage(string line)
    {
        string[] m = line.Split('|');
        switch (m[0])
        {
            // ---- o anfitriao recebe ----
            case "READY":
                if (!isHost || clientReady) break;
                clientReady = true;
                NetStartMatch();
                break;

            case "SHOT":
                if (!isHost || m.Length < 2) break;
                if (clientShot != NotYet || decided) break;
                clientShot = ParseF(m[1]);
                HostCheck();
                break;

            // ---- o convidado recebe ----
            case "ROUND":
                if (isHost || m.Length < 4) break;
                round = ParseI(m[1]);
                SetScores(ParseI(m[2]), ParseI(m[3]));
                BeginNetRound();
                break;

            case "COUNT":
                if (isHost) break;
                StopLocalLoop();
                loop = StartCoroutine(ClientCountdown());
                break;

            case "DRAW":
                if (isHost) break;
                StopLocalLoop();
                EnterDraw();
                break;

            case "RESULT":
                // RESULT|tipo|venc|msA|msC|vitA|vitC -> 7 campos, indices 0 a 6
                if (isHost || m.Length < 7) break;
                StopLocalLoop();
                SetScores(ParseI(m[5]), ParseI(m[6]));
                PresentResult(m[1], m[2], ParseF(m[3]), ParseF(m[4]));
                break;

            case "OVER":
                if (isHost || m.Length < 3) break;
                SetScores(ParseI(m[1]), ParseI(m[2]));
                EndNetMatch();
                break;

            // ---- os dois recebem ----
            case "AGAIN":
                oppWantsAgain = true;
                if (phase == Phase.Over && !connectionLost)
                {
                    if (overDetail != null)
                        overDetail.text = iWantAgain
                            ? "Revanche aceita!"
                            : "O oponente quer revanche! Clique em \"Duelar de novo\".";
                    TryRematch();
                }
                break;

            case "BYE":
                OnNetDisconnected();
                break;
        }
    }

    void OnNetDisconnected()
    {
        if (connectionLost) return;
        connectionLost = true;
        StopAllCoroutines();
        loop = null;
        hostLoop = null;

        phase = Phase.Over;
        ShowPrompt(false);
        SetCounter("", 0f);
        Hush();

        if (overHeadline != null)
        {
            overHeadline.text = "Conexão perdida";
            overHeadline.color = DuelPalette.Ember;
        }
        if (overDetail != null)
            overDetail.text = "O oponente saiu do duelo ou a rede caiu.";

        if (overPanel != null)
        {
            Transform again = overPanel.transform.Find("Again Button");
            if (again != null) again.gameObject.SetActive(false);
            overPanel.SetActive(true);
        }
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        inputLockUntil = Time.unscaledTime + 0.4f;
    }

    // ------------------------------------------------------------------
    // O tiro local (nos dois computadores)
    // ------------------------------------------------------------------

    void NetFire()
    {
        if (firedThisRound) return;

        float ms;
        switch (phase)
        {
            case Phase.Intro:
            case Phase.Countdown:
            case Phase.Standoff:
                ms = -1f;   // antes do sinal: saque adiantado
                break;
            case Phase.Draw:
                ms = Mathf.Max(1f, (float)((Time.realtimeSinceStartupAsDouble - drawTime) * 1000.0));
                break;
            default:
                return;     // entre rounds ou com o duelo encerrado o gatilho nao conta
        }

        firedThisRound = true;
        ShowPrompt(false);

        if (isHost)
        {
            if (decided) return;
            hostShot = ms;
            HostCheck();
        }
        else
        {
            link.Send("SHOT|" + ms.ToString("0.0", CultureInfo.InvariantCulture));
        }
    }

    // ------------------------------------------------------------------
    // Anfitriao: a partida e os rounds
    // ------------------------------------------------------------------

    void NetStartMatch()
    {
        round = 0;
        playerWins = botWins = 0;
        iWantAgain = oppWantsAgain = false;
        HostNextRound(false);
    }

    void HostNextRound(bool repeat)
    {
        if (!repeat) round++;
        hostShot = clientShot = NotYet;
        decided = false;

        link.Send("ROUND|" + round + "|" + playerWins + "|" + botWins);
        BeginNetRound();

        if (hostLoop != null) StopCoroutine(hostLoop);
        hostLoop = StartCoroutine(HostRoundRoutine());
    }

    IEnumerator HostRoundRoutine()
    {
        // fase Intro ja foi aberta por BeginNetRound
        float t = 0f;
        while (t < DuelConfig.IntroHold && !decided) { t += Time.unscaledDeltaTime; yield return null; }
        if (decided) yield break;

        link.Send("COUNT");
        IEnumerator countdown = Countdown();
        while (!decided && countdown.MoveNext()) yield return countdown.Current;
        if (decided) yield break;

        phase = Phase.Standoff;
        float wait = Random.Range(DuelConfig.StandoffMin, DuelConfig.StandoffMax);
        t = 0f;
        while (t < wait && !decided) { t += Time.unscaledDeltaTime; yield return null; }
        if (decided) yield break;

        // o sinal sai para o convidado e aparece aqui no mesmo quadro
        link.Send("DRAW");
        EnterDraw();

        while (!decided)
        {
            HostCheck();
            yield return null;
        }
        hostLoop = null;
    }

    /// <summary>Olha os tiros que ja chegaram e, se der, decide o round.</summary>
    void HostCheck()
    {
        if (!isHost || decided) return;

        // saque adiantado decide na hora, em qualquer fase
        if (hostShot == -1f) { Decide("FOUL", "C"); return; }
        if (clientShot == -1f) { Decide("FOUL", "H"); return; }

        if (phase != Phase.Draw) return;

        float elapsed = (float)((Time.realtimeSinceStartupAsDouble - drawTime) * 1000.0);
        bool hostIn = hostShot >= 0f;
        bool clientIn = clientShot >= 0f;

        if (hostIn && clientIn)
        {
            int h = Mathf.RoundToInt(hostShot);
            int c = Mathf.RoundToInt(clientShot);
            if (h == c) Decide("TIE", "N");
            else Decide("DRAW", h < c ? "H" : "C");
        }
        else if (hostIn)
        {
            // o tiro do convidado pode estar viajando pela rede: espera um pouco
            if (elapsed > hostShot + NetGraceMs) Decide("DRAW", "H");
        }
        else if (clientIn)
        {
            // se o anfitriao ainda nao atirou, a reacao dele ja e maior que o tempo passado
            if (elapsed >= clientShot) Decide("DRAW", "C");
        }
        else if (elapsed > NetNoShotMs)
        {
            Decide("NONE", "N");
        }
    }

    void Decide(string kind, string winner)
    {
        decided = true;
        phase = Phase.Resolve;
        StopLocalLoop();

        if (winner == "H") playerWins++;
        else if (winner == "C") botWins++;

        link.Send("RESULT|" + kind + "|" + winner + "|" + Ms(hostShot) + "|" + Ms(clientShot) +
                  "|" + playerWins + "|" + botWins);
        PresentResult(kind, winner, hostShot, clientShot);
        StartCoroutine(HostAfterResult(kind == "TIE" || kind == "NONE"));
    }

    IEnumerator HostAfterResult(bool repeat)
    {
        yield return new WaitForSecondsRealtime(DuelConfig.ResultHold);
        if (connectionLost) yield break;

        if (playerWins >= DuelConfig.RoundsToWin || botWins >= DuelConfig.RoundsToWin)
        {
            link.Send("OVER|" + playerWins + "|" + botWins);
            EndNetMatch();
        }
        else
        {
            HostNextRound(repeat);
        }
    }

    // ------------------------------------------------------------------
    // Os dois: fases na tela
    // ------------------------------------------------------------------

    void BeginNetRound()
    {
        StopLocalLoop();
        if (overPanel != null) overPanel.SetActive(false);
        if (player != null) player.ResetPose();
        if (bot != null) bot.ResetPose();

        firedThisRound = false;
        iWantAgain = oppWantsAgain = false;
        phase = Phase.Intro;
        RenderHud();

        Say("Round " + round,
            round == 1 ? "Não saque antes do sinal." : "Placar: você " + playerWins + " x " + botWins + " oponente",
            DuelPalette.Dust);
        SetCounter("", 0f);
        ShowPrompt(true);
    }

    IEnumerator ClientCountdown()
    {
        yield return Countdown();
        if (phase == Phase.Countdown) phase = Phase.Standoff;   // agora e esperar o DRAW do anfitriao
        loop = null;
    }

    /// <summary>Os 3 segundos da contagem, com o tique e a barra. Igual ao modo solo.</summary>
    IEnumerator Countdown()
    {
        phase = Phase.Countdown;
        Hush();
        for (int n = 3; n >= 1; n--)
        {
            if (counterValue != null) counterValue.text = n.ToString();
            if (sfx != null) sfx.Tick(3 - n);

            float t = 0f;
            while (t < 1f)
            {
                t += Time.unscaledDeltaTime;
                if (counterFill != null)
                    counterFill.fillAmount = Mathf.Clamp01((n - t) / DuelConfig.CountdownSeconds);
                yield return null;
            }
        }
        SetCounter("", 0f);
    }

    void EnterDraw()
    {
        phase = Phase.Draw;
        SetCounter("", 0f);
        ShowPrompt(false);
        Say("SAQUE!", "", DuelPalette.Sun);
        if (sfx != null) sfx.Signal();
        drawTime = Time.realtimeSinceStartupAsDouble;
    }

    /// <summary>
    /// Mostra o resultado do round do ponto de vista DESTE computador.
    /// Os dados vem sempre do lado do anfitriao (H/C, msA/msC) e aqui viram "eu/oponente".
    /// </summary>
    void PresentResult(string kind, string winner, float hostMs, float clientMs)
    {
        phase = Phase.Resolve;
        ShowPrompt(false);
        SetCounter("", 0f);

        string me = isHost ? "H" : "C";
        bool iWon = winner == me;
        float myMs = isHost ? hostMs : clientMs;
        float oppMs = isHost ? clientMs : hostMs;

        StopLocalLoop();
        loop = StartCoroutine(PresentRoutine(kind, winner == "N" ? 0 : (iWon ? 1 : -1), myMs, oppMs));
    }

    IEnumerator PresentRoutine(string kind, int result, float myMs, float oppMs)
    {
        const float stingDelay = 0.22f;
        RenderHud();

        if (kind == "FOUL")
        {
            if (sfx != null) sfx.Foul();
            if (result > 0)
                Say("O OPONENTE QUEIMOU A LARGADA", "Ele sacou antes do sinal. O round é seu.", DuelPalette.Sun);
            else
                Say("SAQUE ADIANTADO", "Você puxou o gatilho antes do sinal.", DuelPalette.Ember);

            yield return new WaitForSecondsRealtime(DuelConfig.FoulShotDelay);
            if (result > 0) { Shoot(player); if (bot != null) bot.Fall(); }
            else { Shoot(bot); if (player != null) player.Fall(); }
        }
        else if (kind == "DRAW" && result > 0)
        {
            Shoot(player);
            if (bot != null) bot.Fall();

            bool record = myMs >= DuelConfig.RecordFloor && (bestMs <= 0f || myMs < bestMs);
            if (record)
            {
                bestMs = myMs;
                PlayerPrefs.SetFloat(DuelConfig.BestKey, myMs);
                PlayerPrefs.Save();
                RenderHud();
            }

            string detail = "Você: " + Mathf.RoundToInt(myMs) + " ms" + (record ? " (novo recorde)" : "");
            detail += oppMs >= 0f ? "   ·   Oponente: " + Mathf.RoundToInt(oppMs) + " ms" : "   ·   O oponente nem sacou";
            Say("VOCÊ SACOU PRIMEIRO", detail, DuelPalette.Sun);

            yield return new WaitForSecondsRealtime(stingDelay);
            if (sfx != null) sfx.Win();
        }
        else if (kind == "DRAW")
        {
            Shoot(bot);
            if (player != null) player.Fall();

            string detail = "Oponente: " + Mathf.RoundToInt(oppMs) + " ms";
            detail += myMs >= 0f ? "   ·   Você: " + Mathf.RoundToInt(myMs) + " ms" : "   ·   Você não sacou a tempo";
            Say("TARDE DEMAIS", detail, DuelPalette.Ember);

            yield return new WaitForSecondsRealtime(stingDelay);
            if (sfx != null) sfx.Lose();
        }
        else if (kind == "TIE")
        {
            Shoot(player);
            Shoot(bot);
            Say("EMPATE", "Os dois sacaram em " + Mathf.RoundToInt(myMs) + " ms. O round vai ser repetido.", DuelPalette.Dust);
        }
        else
        {
            Say("NINGUÉM SACOU", "O round vai ser repetido.", DuelPalette.Dust);
        }
        loop = null;
    }

    void EndNetMatch()
    {
        StopLocalLoop();
        phase = Phase.Over;
        Hush();
        SetCounter("", 0f);
        ShowPrompt(false);

        bool won = playerWins >= DuelConfig.RoundsToWin;
        if (overHeadline != null)
        {
            overHeadline.text = won ? "O sol nasce pra você" : "O oponente levou a melhor";
            overHeadline.color = won ? DuelPalette.Sun : DuelPalette.Ember;
        }
        if (overDetail != null)
            overDetail.text = "Placar final: você " + playerWins + " x " + botWins + " oponente." +
                              (oppWantsAgain ? " O oponente quer revanche!" : "");
        if (overPanel != null) overPanel.SetActive(true);

        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        inputLockUntil = Time.unscaledTime + 0.4f;
    }

    // ------------------------------------------------------------------
    // Botões da tela de fim
    // ------------------------------------------------------------------

    void NetPlayAgain()
    {
        if (connectionLost) { BackToMenu(); return; }
        if (phase != Phase.Over || iWantAgain) return;

        iWantAgain = true;
        link.Send("AGAIN");
        if (overDetail != null)
            overDetail.text = oppWantsAgain ? "Revanche aceita!" : "Esperando o oponente aceitar a revanche...";
        TryRematch();
    }

    /// <summary>A revanche so comeca quando os dois pediram. Quem comeca e o anfitriao.</summary>
    void TryRematch()
    {
        if (!isHost || !iWantAgain || !oppWantsAgain) return;
        if (overPanel != null) overPanel.SetActive(false);
        NetStartMatch();
    }

    void NetLeave()
    {
        if (link == null) return;
        link.MessageReceived -= OnNetMessage;
        link.Disconnected -= OnNetDisconnected;
        link.Send("BYE");
        link.Shutdown();
        link = null;
        net = false;
    }

    // ------------------------------------------------------------------
    // Utilidades
    // ------------------------------------------------------------------

    /// <summary>Os placares vem do lado do anfitriao; aqui viram "eu" (playerWins) e "oponente" (botWins).</summary>
    void SetScores(int hostWins, int clientWins)
    {
        playerWins = isHost ? hostWins : clientWins;
        botWins = isHost ? clientWins : hostWins;
        RenderHud();
    }

    void RenderNetHud()
    {
        if (roundLabel != null)
            roundLabel.text = (round > 0 ? "Round " + round + "  ·  " : "") + "melhor de " + DuelConfig.MaxRounds;
        if (bestLabel != null)
            bestLabel.text = (isHost ? "Rede local: você hospeda" : "Rede local: você entrou") +
                             (bestMs > 0f ? "  ·  recorde " + Mathf.RoundToInt(bestMs) + " ms" : "");
        if (botNameLabel != null) botNameLabel.text = "Oponente";
    }

    void StopLocalLoop()
    {
        if (loop != null) { StopCoroutine(loop); loop = null; }
    }

    static string Ms(float value)
    {
        return value.ToString("0.0", CultureInfo.InvariantCulture);
    }

    static float ParseF(string text)
    {
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value);
        return value;
    }

    static int ParseI(string text)
    {
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value);
        return value;
    }
}
