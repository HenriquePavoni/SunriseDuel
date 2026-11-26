using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// O duelo inteiro. A rodada e uma corrotina que percorre as fases em ordem;
/// o input do jogador pode interromper essa corrotina a qualquer momento, e e
/// justamente em QUAL fase ele interrompe que o round se decide.
///
///   Intro -> Countdown (3s) -> Standoff (espera aleatoria) -> Draw -> Resolve
///
/// Sacar antes da fase Draw e falta. Sacar durante Draw e uma disputa de
/// milissegundos contra o bot.
///
/// MODO REDE (DuelGame.Net.cs): quando existe uma conexao NetLink, o bandido
/// sai e o oponente e o outro computador. Em cada tela, "Você" fica a esquerda
/// e o oponente a direita. O anfitriao manda nas fases e decide os rounds.
/// </summary>
public partial class DuelGame : MonoBehaviour
{
    enum Phase { Intro, Countdown, Standoff, Draw, Resolve, Over }
    enum Outcome { Win, Lose, Foul }

    [Header("Cena")]
    public Duelist player;
    public Duelist bot;
    public SfxKit sfx;
    public CanvasGroup screenFlash;

    [Header("HUD")]
    public TMP_Text counterValue;
    public Image counterFill;
    public TMP_Text tallyPlayer;
    public TMP_Text tallyBot;
    public TMP_Text roundLabel;
    public TMP_Text bestLabel;
    public TMP_Text botNameLabel;
    public TMP_Text promptLabel;

    [Header("Anúncio central")]
    public CanvasGroup calloutGroup;
    public TMP_Text calloutHeadline;
    public TMP_Text calloutDetail;

    [Header("Fim de duelo")]
    public GameObject overPanel;
    public TMP_Text overHeadline;
    public TMP_Text overDetail;

    Phase phase = Phase.Intro;
    int round, playerWins, botWins;
    double drawTime;
    float botMs, bestMs;
    float calloutScale = 1f;
    float inputLockUntil;
    Coroutine loop;

    // ------------------------------------------------------------------
    // Ciclo de vida
    // ------------------------------------------------------------------

    void Start()
    {
        bestMs = PlayerPrefs.GetFloat(DuelConfig.BestKey, 0f);
        if (overPanel != null) overPanel.SetActive(false);
        Hush();

        if (NetLink.Active) NetStart();   // duelo contra o outro computador
        else StartMatch();                // duelo contra o bandido
    }

    void Update()
    {
        // o clarão do disparo some sozinho
        if (screenFlash != null && screenFlash.alpha > 0f)
            screenFlash.alpha = Mathf.MoveTowards(screenFlash.alpha, 0f, 3.2f * Time.deltaTime);

        // o anúncio entra com um soco e assenta
        if (calloutHeadline != null)
        {
            calloutScale = Mathf.MoveTowards(calloutScale, 1f, 3.5f * Time.deltaTime);
            calloutHeadline.transform.localScale = Vector3.one * calloutScale;
        }

        if (DuelInput.MutePressed() && sfx != null)
        {
            bool muted = sfx.ToggleMute();
            if (promptLabel != null) promptLabel.text = muted ? "Som desligado" : "Espaço para sacar";
        }

        if (Time.unscaledTime < inputLockUntil) return;

        if (phase == Phase.Over)
        {
            // aqui o mouse é dos botões "Duelar de novo" e "Voltar ao menu"
            if (DuelInput.SubmitPressed()) PlayAgain();
            return;
        }

        if (DuelInput.FirePressed())
        {
            if (net) NetFire();
            else OnFire();
        }
    }

    void OnFire()
    {
        switch (phase)
        {
            case Phase.Intro:
            case Phase.Countdown:
            case Phase.Standoff:
                Resolve(Outcome.Foul, 0f);
                break;

            case Phase.Draw:
                float reaction = (float)((Time.realtimeSinceStartupAsDouble - drawTime) * 1000.0);
                Resolve(Outcome.Win, Mathf.Max(1f, reaction));
                break;
        }
    }

    // ------------------------------------------------------------------
    // A partida
    // ------------------------------------------------------------------

    void StartMatch()
    {
        round = 0;
        playerWins = 0;
        botWins = 0;
        if (overPanel != null) overPanel.SetActive(false);
        NextRound();
    }

    void NextRound()
    {
        if (loop != null) { StopCoroutine(loop); loop = null; }
        if (player != null) player.ResetPose();
        if (bot != null) bot.ResetPose();

        round++;
        RenderHud();
        loop = StartCoroutine(RoundRoutine());
    }

    IEnumerator RoundRoutine()
    {
        // --- apresentacao do round ---
        phase = Phase.Intro;
        Say("Round " + round,
            round == 1 ? "Não saque antes do sinal."
                       : "O bandido está " + DuelConfig.TierFor(round) + ".",
            DuelPalette.Dust);
        SetCounter("", 0f);
        ShowPrompt(true);
        yield return new WaitForSecondsRealtime(DuelConfig.IntroHold);

        // --- o contador de 3 segundos ---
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
                // segundos que faltam, normalizados: 3 -> 0
                if (counterFill != null)
                    counterFill.fillAmount = Mathf.Clamp01((n - t) / DuelConfig.CountdownSeconds);
                yield return null;
            }
        }
        SetCounter("", 0f);

        // --- a espera que ninguem consegue decorar ---
        phase = Phase.Standoff;
        yield return new WaitForSecondsRealtime(
            Random.Range(DuelConfig.StandoffMin, DuelConfig.StandoffMax));

        // --- o sinal: a largada e a mesma para os dois ---
        phase = Phase.Draw;
        ShowPrompt(false);
        Say("SAQUE!", "", DuelPalette.Sun);
        if (sfx != null) sfx.Signal();

        drawTime = Time.realtimeSinceStartupAsDouble;
        botMs = DuelConfig.BotReactionFor(round);
        yield return new WaitForSecondsRealtime(botMs / 1000f);

        // se a corrotina chegou ate aqui, o jogador nao sacou a tempo
        Resolve(Outcome.Lose, botMs);
    }

    void Resolve(Outcome outcome, float ms)
    {
        if (loop != null) { StopCoroutine(loop); loop = null; }
        phase = Phase.Resolve;
        ShowPrompt(false);
        loop = StartCoroutine(ResolveRoutine(outcome, ms));
    }

    IEnumerator ResolveRoutine(Outcome outcome, float ms)
    {
        const float stingDelay = 0.22f;

        if (outcome == Outcome.Foul)
        {
            botWins++;
            if (sfx != null) sfx.Foul();
            Say("SAQUE ADIANTADO", "Você puxou o gatilho antes do sinal.", DuelPalette.Ember);
            RenderHud();

            yield return new WaitForSecondsRealtime(DuelConfig.FoulShotDelay);
            Shoot(bot);
            if (player != null) player.Fall();
            yield return new WaitForSecondsRealtime(DuelConfig.ResultHold - DuelConfig.FoulShotDelay);
        }
        else if (outcome == Outcome.Win)
        {
            playerWins++;
            Shoot(player);
            if (bot != null) bot.Fall();

            // abaixo do piso humano o saque foi chute que deu certo: vale o round,
            // mas nao entra no recorde, senao o placar vira ficcao
            bool record = ms >= DuelConfig.RecordFloor && (bestMs <= 0f || ms < bestMs);
            if (record)
            {
                bestMs = ms;
                PlayerPrefs.SetFloat(DuelConfig.BestKey, ms);
                PlayerPrefs.Save();
            }

            Say("VOCÊ SACOU PRIMEIRO",
                Mathf.RoundToInt(ms) + (record ? " ms, novo recorde" : " ms"),
                DuelPalette.Sun);
            RenderHud();

            yield return new WaitForSecondsRealtime(stingDelay);
            if (sfx != null) sfx.Win();
            yield return new WaitForSecondsRealtime(DuelConfig.ResultHold - stingDelay);
        }
        else
        {
            botWins++;
            Shoot(bot);
            if (player != null) player.Fall();
            Say("TARDE DEMAIS", "O bandido sacou em " + Mathf.RoundToInt(ms) + " ms.", DuelPalette.Ember);
            RenderHud();

            yield return new WaitForSecondsRealtime(stingDelay);
            if (sfx != null) sfx.Lose();
            yield return new WaitForSecondsRealtime(DuelConfig.ResultHold - stingDelay);
        }

        loop = null;   // a corrotina acaba aqui; quem vier depois nao deve para-la

        if (playerWins >= DuelConfig.RoundsToWin || botWins >= DuelConfig.RoundsToWin) EndMatch();
        else NextRound();
    }

    void EndMatch()
    {
        phase = Phase.Over;
        Hush();
        SetCounter("", 0f);

        bool won = playerWins >= DuelConfig.RoundsToWin;
        if (overHeadline != null)
        {
            overHeadline.text = won ? "O sol nasce pra você" : "Fim da linha";
            overHeadline.color = won ? DuelPalette.Sun : DuelPalette.Ember;
        }
        if (overDetail != null)
        {
            overDetail.text = won
                ? "Duelo vencido por " + playerWins + " a " + botWins + "." +
                  (bestMs > 0f ? " Seu saque mais rápido: " + Mathf.RoundToInt(bestMs) + " ms." : "")
                : "O bandido levou por " + botWins + " a " + playerWins + ". A cidade ficou com ele.";
        }
        if (overPanel != null) overPanel.SetActive(true);

        // sem nada selecionado, Espaço nao dispara o botao por conta propria
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        inputLockUntil = Time.unscaledTime + 0.4f;
    }

    // ------------------------------------------------------------------
    // Ligados aos botoes da tela de fim
    // ------------------------------------------------------------------

    public void PlayAgain()
    {
        if (net) { NetPlayAgain(); return; }
        if (overPanel != null) overPanel.SetActive(false);
        Hush();
        StartMatch();
    }

    public void BackToMenu()
    {
        if (net) NetLeave();
        SceneManager.LoadScene("MenuScene");
    }

    // ------------------------------------------------------------------
    // Apresentacao
    // ------------------------------------------------------------------

    void Shoot(Duelist who)
    {
        if (who != null) who.Fire();
        if (sfx != null) sfx.Shot();
        if (screenFlash != null) screenFlash.alpha = 0.85f;
    }

    void Say(string headline, string detail, Color tint)
    {
        if (calloutHeadline != null)
        {
            calloutHeadline.text = headline;
            calloutHeadline.color = tint;
        }
        if (calloutDetail != null) calloutDetail.text = detail;
        if (calloutGroup != null) calloutGroup.alpha = 1f;
        calloutScale = 1.6f;
    }

    void Hush()
    {
        if (calloutGroup != null) calloutGroup.alpha = 0f;
    }

    void SetCounter(string text, float fill)
    {
        if (counterValue != null) counterValue.text = text;
        if (counterFill != null) counterFill.fillAmount = fill;
    }

    void ShowPrompt(bool on)
    {
        if (promptLabel != null) promptLabel.enabled = on;
    }

    void RenderHud()
    {
        if (tallyPlayer != null) tallyPlayer.text = playerWins.ToString();
        if (tallyBot != null) tallyBot.text = botWins.ToString();
        if (net) { RenderNetHud(); return; }
        if (roundLabel != null) roundLabel.text = "Round " + round + " de " + DuelConfig.MaxRounds;
        if (bestLabel != null)
            bestLabel.text = bestMs > 0f
                ? "Recorde: " + Mathf.RoundToInt(bestMs) + " ms"
                : "Recorde: ainda nenhum";
        if (botNameLabel != null)
            botNameLabel.text = round > 0 ? "O Bandido, " + DuelConfig.TierFor(round) : "O Bandido";
    }
}
