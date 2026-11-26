using UnityEngine;

/// <summary>
/// Todas as regras do duelo num lugar so. Mexer aqui muda o jogo inteiro
/// sem precisar caçar numero solto no meio do codigo.
/// </summary>
public static class DuelConfig
{
    // --- Objetivos: o que da proposito a jogada ---
    public const int RoundsToWin = 3;      // vencer 3 rounds fecha o duelo
    public const int MaxRounds   = 5;      // melhor de 5

    // --- Regras: o que restringe a acao do jogador ---
    public const float CountdownSeconds = 3f;    // o contador de 3 segundos
    public const float StandoffMin      = 0.6f;  // espera aleatoria depois da contagem...
    public const float StandoffMax      = 2.6f;  // ...para o sinal nunca vir na mesma hora

    // --- Desafio: o bot fica mais rapido a cada round (em milissegundos) ---
    public static readonly float[] BotReaction = { 520f, 430f, 350f, 275f, 210f };
    public const float BotJitter = 45f;

    public static readonly string[] BotTier =
        { "destreinado", "desconfiado", "afiado", "veterano", "lendário" };

    // --- Ritmo da apresentacao ---
    public const float IntroHold     = 1.5f;
    public const float ResultHold    = 2.3f;
    public const float FoulShotDelay = 0.45f;

    public const float RecordFloor = 100f;   // piso do reflexo humano, em ms

    public const string BestKey = "SunriseDuel.Best";

    /// <summary>Reacao do bot no round pedido, ja com a variacao aleatoria.</summary>
    public static float BotReactionFor(int round)
    {
        int index = Mathf.Clamp(round - 1, 0, BotReaction.Length - 1);
        return BotReaction[index] + Random.Range(-BotJitter, BotJitter);
    }

    public static string TierFor(int round)
    {
        return BotTier[Mathf.Clamp(round - 1, 0, BotTier.Length - 1)];
    }
}

/// <summary>As cores do amanhecer, iguais as da versao HTML.</summary>
public static class DuelPalette
{
    public static readonly Color Night = new Color32(0x1b, 0x10, 0x33, 0xff);
    public static readonly Color Ember = new Color32(0xd6, 0x33, 0x5a, 0xff);
    public static readonly Color Sun   = new Color32(0xff, 0xd1, 0x66, 0xff);
    public static readonly Color Dust  = new Color32(0xf5, 0xe6, 0xc8, 0xff);
}
