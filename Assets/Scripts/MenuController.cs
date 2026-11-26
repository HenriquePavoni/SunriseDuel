using UnityEngine;

/// <summary>
/// Cena inicial: mostra titulo, regras e objetivo, e leva para a arena.
/// Dois caminhos: "Contra o bandido" (o jogo original, sozinho) e
/// "Duelo em rede" (abre o lobby da rede local, montado pelo LanLobby).
/// Espaço/Enter tambem comeca o duelo contra o bandido, desde que o lobby
/// esteja fechado.
/// </summary>
public class MenuController : MonoBehaviour
{
    public const string GameSceneName = "GameScene";

    [SerializeField] ScreenFade fade;
    LanLobby lobby;
    bool leaving;

    public void Bind(ScreenFade screenFade) { fade = screenFade; }

    void Awake()
    {
        // voltou de um duelo em rede: a conexao antiga nao serve mais
        if (NetLink.Instance != null) NetLink.Instance.Shutdown();

        lobby = GetComponent<LanLobby>();
        if (lobby == null) lobby = gameObject.AddComponent<LanLobby>();
        lobby.Build(this);
    }

    void Update()
    {
        // só teclado: com botões na tela, o clique do mouse pertence a eles
        if (!leaving && (lobby == null || !lobby.IsOpen) && DuelInput.SubmitPressed()) StartDuel();
    }

    /// <summary>Ligado ao botao "Contra o bandido" (o antigo "Começar o duelo").</summary>
    public void StartDuel()
    {
        if (leaving) return;
        if (NetLink.Instance != null) NetLink.Instance.Shutdown();
        GoToArena();
    }

    /// <summary>Chamado pelo lobby assim que os dois computadores se conectam.</summary>
    public void StartNetworkDuel()
    {
        if (leaving) return;
        GoToArena();
    }

    void GoToArena()
    {
        leaving = true;
        if (fade != null) StartCoroutine(fade.LoadScene(GameSceneName));
        else UnityEngine.SceneManagement.SceneManager.LoadScene(GameSceneName);
    }
}
