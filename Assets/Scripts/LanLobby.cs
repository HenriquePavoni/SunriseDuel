using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// O lobby da rede local, montado por codigo quando o menu abre (nao precisa
/// rodar "Montar cenas" de novo).
///
///   - "Hospedar partida": este PC vira o anfitriao e espera o oponente.
///   - Lista de partidas achadas na rede: um clique para entrar.
///   - Campo de IP + "Conectar": para quando a procura automatica nao acha.
///
/// Quando a conexao fecha, os dois computadores vao juntos para a arena.
/// </summary>
public class LanLobby : MonoBehaviour
{
    enum State { Idle, Hosting, Joining, Connected }

    const int Slots = 3;
    static readonly Color Sun   = new Color32(0xff, 0xd1, 0x66, 0xff);
    static readonly Color Dust  = new Color32(0xf5, 0xe6, 0xc8, 0xff);
    static readonly Color Ember = new Color32(0xd6, 0x33, 0x5a, 0xff);

    public bool IsOpen => panel != null && panel.activeSelf;

    MenuController menu;
    GameObject panel;
    Button hostButton;
    TMP_Text statusLabel;
    TMP_Text foundLabel;
    readonly Button[] slotButtons = new Button[Slots];
    readonly string[] slotAddress = new string[Slots];
    TMP_InputField ipField;
    State state = State.Idle;
    string hostingIps = "";

    // ------------------------------------------------------------------
    // Montagem
    // ------------------------------------------------------------------

    public void Build(MenuController owner)
    {
        menu = owner;

        GameObject startGo = GameObject.Find("Start Button");
        Button start = startGo != null ? startGo.GetComponent<Button>() : null;
        Canvas canvas = start != null ? start.GetComponentInParent<Canvas>() : FindFirstObjectByType<Canvas>();
        if (canvas == null)
        {
            Debug.LogError("Sunrise Duel: menu sem Canvas; rode Sunrise Duel > Montar cenas.");
            return;
        }

        if (start == null)
        {
            Debug.LogError("Sunrise Duel: não achei o 'Start Button' do menu; rode Sunrise Duel > Montar cenas.");
            return;
        }

        // o botão original vira "Contra o bandido" e ganha um irmão ao lado
        RectTransform startRect = (RectTransform)start.transform;
        Vector2 basePos = startRect.anchoredPosition;
        startRect.anchoredPosition = new Vector2(basePos.x - 240f, basePos.y);
        startRect.sizeDelta = new Vector2(440f, startRect.sizeDelta.y);
        SetCaption(start, "Contra o bandido");

        Button network = CloneButton(start, start.transform.parent, "Network Button", "Duelo em rede",
                                     new Vector2(basePos.x + 240f, basePos.y), new Vector2(440f, startRect.sizeDelta.y));
        network.onClick.AddListener(Open);
        network.transform.SetSiblingIndex(start.transform.GetSiblingIndex() + 1);   // abaixo da cortina de fade

        BuildPanel(canvas.transform, start);
        panel.SetActive(false);
    }

    void BuildPanel(Transform canvas, Button template)
    {
        panel = new GameObject("LAN Lobby", typeof(RectTransform), typeof(Image));
        RectTransform rect = (RectTransform)panel.transform;
        rect.SetParent(canvas, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        panel.GetComponent<Image>().color = new Color(0.04f, 0.01f, 0.06f, 0.93f);   // bloqueia cliques no menu atrás

        // a cortina de fade precisa continuar por cima de tudo
        Transform curtain = canvas.Find("Fade Curtain");
        if (curtain != null) panel.transform.SetSiblingIndex(curtain.GetSiblingIndex());

        Label("Lobby Title", "Duelo em rede local", 84, FontStyles.Bold, Sun, new Vector2(1400, 110), new Vector2(0, 410));

        hostButton = CloneButton(template, panel.transform, "Host Button", "Hospedar partida",
                                 new Vector2(0, 285), new Vector2(520, 88));
        hostButton.onClick.AddListener(HostClicked);

        statusLabel = Label("Lobby Status", "", 32, FontStyles.Normal, Dust, new Vector2(1500, 120), new Vector2(0, 165));

        foundLabel = Label("Found Label", "", 32, FontStyles.Italic, new Color(0.96f, 0.9f, 0.78f, 0.75f),
                           new Vector2(1400, 50), new Vector2(0, 65));

        for (int i = 0; i < Slots; i++)
        {
            int index = i;
            slotButtons[i] = CloneButton(template, panel.transform, "Found Host " + (i + 1), "",
                                         new Vector2(0, -15 - i * 85), new Vector2(760, 72));
            slotButtons[i].onClick.AddListener(() => JoinSlot(index));
            slotButtons[i].gameObject.SetActive(false);
        }

        Label("Manual Label", "Não apareceu? Digite o IP que aparece na tela do anfitrião:", 28, FontStyles.Normal,
              new Color(0.96f, 0.9f, 0.78f, 0.75f), new Vector2(1400, 44), new Vector2(0, -275));

        ipField = MakeInputField(new Vector2(-170, -345), new Vector2(460, 76));
        ipField.onSubmit.AddListener(_ => ConnectClicked());

        Button connect = CloneButton(template, panel.transform, "Connect Button", "Conectar",
                                     new Vector2(255, -345), new Vector2(300, 76));
        connect.onClick.AddListener(ConnectClicked);

        Button back = CloneButton(template, panel.transform, "Back Button", "Voltar",
                                  new Vector2(0, -450), new Vector2(300, 66));
        back.onClick.AddListener(Close);
    }

    TMP_Text Label(string name, string text, float size, FontStyles style, Color color, Vector2 rectSize, Vector2 pos)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(panel.transform, false);
        rect.sizeDelta = rectSize;
        rect.anchoredPosition = pos;

        TextMeshProUGUI label = go.AddComponent<TextMeshProUGUI>();
        label.text = text;
        label.fontSize = size;
        label.fontStyle = style;
        label.color = color;
        label.alignment = TextAlignmentOptions.Center;
        label.enableAutoSizing = true;
        label.fontSizeMin = size * 0.5f;
        label.fontSizeMax = size;
        label.raycastTarget = false;
        return label;
    }

    static Button CloneButton(Button template, Transform parent, string name, string caption, Vector2 pos, Vector2 size)
    {
        Button copy = Instantiate(template, parent, false);
        copy.name = name;
        copy.onClick = new Button.ButtonClickedEvent();   // tira o listener do botão original
        RectTransform rect = (RectTransform)copy.transform;
        rect.anchoredPosition = pos;
        rect.sizeDelta = size;
        SetCaption(copy, caption);
        return copy;
    }

    static void SetCaption(Button button, string caption)
    {
        TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
        if (label == null || label.text == caption) return;
        label.text = caption;
        label.enableAutoSizing = true;
        label.fontSizeMin = 18f;
        label.fontSizeMax = 38f;
    }

    TMP_InputField MakeInputField(Vector2 pos, Vector2 size)
    {
        GameObject go = TMP_DefaultControls.CreateInputField(new TMP_DefaultControls.Resources());
        go.name = "IP Field";
        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(panel.transform, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = pos;

        Image background = go.GetComponent<Image>();
        if (background != null) background.color = Dust;

        TMP_InputField field = go.GetComponent<TMP_InputField>();
        field.lineType = TMP_InputField.LineType.SingleLine;
        field.characterLimit = 64;
        field.pointSize = 34f;

        if (field.textComponent != null)
        {
            field.textComponent.color = new Color32(0x1a, 0x07, 0x10, 0xff);
            field.textComponent.alignment = TextAlignmentOptions.MidlineLeft;
        }
        TMP_Text placeholder = field.placeholder as TMP_Text;
        if (placeholder != null)
        {
            placeholder.text = "ex: 192.168.0.15";
            placeholder.alignment = TextAlignmentOptions.MidlineLeft;
            placeholder.color = new Color(0.1f, 0.03f, 0.06f, 0.45f);
        }

        // o texto não pode encostar na borda do campo
        if (field.textViewport != null)
        {
            field.textViewport.offsetMin = new Vector2(18f, 6f);
            field.textViewport.offsetMax = new Vector2(-18f, -6f);
        }
        return field;
    }

    // ------------------------------------------------------------------
    // Abrir e fechar
    // ------------------------------------------------------------------

    public void Open()
    {
        if (panel == null) return;
        panel.SetActive(true);
        NetLink link = NetLink.Ensure();
        link.Connected -= OnConnected;
        link.Connected += OnConnected;
        GoIdle("");
    }

    public void Close()
    {
        if (NetLink.Instance != null) NetLink.Instance.Shutdown();
        state = State.Idle;
        if (panel != null) panel.SetActive(false);
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
    }

    void OnDestroy()
    {
        if (NetLink.Instance != null) NetLink.Instance.Connected -= OnConnected;
    }

    void GoIdle(string message)
    {
        state = State.Idle;
        hostButton.interactable = true;
        SetCaption(hostButton, "Hospedar partida");
        statusLabel.color = message.Length > 0 ? Ember : Dust;
        statusLabel.text = message.Length > 0
            ? message
            : "Um computador hospeda, o outro entra. Os dois precisam estar na mesma rede (mesmo Wi-Fi ou roteador).";
        NetLink.Ensure().StartSeeking();
    }

    // ------------------------------------------------------------------
    // Botões
    // ------------------------------------------------------------------

    void HostClicked()
    {
        NetLink link = NetLink.Ensure();

        if (state == State.Hosting)   // o mesmo botão cancela
        {
            link.Shutdown();
            GoIdle("");
            return;
        }

        if (!link.Host())
        {
            GoIdle(link.LastError);
            return;
        }

        state = State.Hosting;
        SetCaption(hostButton, "Cancelar");
        List<string> ips = NetLink.LocalAddresses();
        hostingIps = ips.Count > 0 ? string.Join("  ou  ", ips) : "(não achei o IP; veja com ipconfig)";
        statusLabel.color = Dust;
        statusLabel.text = "Esperando o oponente...\nSeu IP: <color=#FFD166><b>" + hostingIps + "</b></color>";
    }

    void JoinSlot(int index)
    {
        if (!string.IsNullOrEmpty(slotAddress[index])) Join(slotAddress[index]);
    }

    void ConnectClicked()
    {
        string ip = ipField != null ? ipField.text.Trim() : "";
        if (ip.Length == 0)
        {
            statusLabel.color = Ember;
            statusLabel.text = "Digite o IP do anfitrião primeiro.";
            return;
        }
        Join(ip);
    }

    void Join(string ip)
    {
        if (state == State.Joining || state == State.Connected) return;
        if (state == State.Hosting)
        {
            statusLabel.text = "Você está hospedando. Clique em Cancelar antes de entrar em outra partida.\nSeu IP: " + hostingIps;
            return;
        }
        state = State.Joining;
        hostButton.interactable = false;
        HideSlots();
        statusLabel.color = Dust;
        statusLabel.text = "Conectando em " + ip + "...";
        NetLink.Ensure().Join(ip);
    }

    void OnConnected()
    {
        if (!IsOpen) return;
        state = State.Connected;
        hostButton.interactable = false;
        HideSlots();
        statusLabel.color = Sun;
        statusLabel.text = "Conectado! Preparando o duelo...";
        menu.StartNetworkDuel();
    }

    // ------------------------------------------------------------------
    // Atualização da tela
    // ------------------------------------------------------------------

    void Update()
    {
        if (!IsOpen) return;
        NetLink link = NetLink.Instance;
        if (link == null) return;

        if (state == State.Joining && !string.IsNullOrEmpty(link.LastError))
        {
            hostButton.interactable = true;
            GoIdle(link.LastError);
        }

        if (state != State.Idle)
        {
            foundLabel.text = "";
            return;
        }

        int shown = 0;
        foreach (KeyValuePair<string, string> host in link.FoundHosts)
        {
            if (shown >= Slots) break;
            slotAddress[shown] = host.Key;
            slotButtons[shown].gameObject.SetActive(true);
            SetCaption(slotButtons[shown], "Entrar na partida de " + host.Value + "  (" + host.Key + ")");
            shown++;
        }
        for (int i = shown; i < Slots; i++)
        {
            slotAddress[i] = null;
            slotButtons[i].gameObject.SetActive(false);
        }

        foundLabel.text = shown > 0
            ? "Partidas encontradas na rede:"
            : "Procurando partidas na rede" + new string('.', 1 + (int)(Time.unscaledTime * 2f) % 3);
    }

    void HideSlots()
    {
        foundLabel.text = "";
        for (int i = 0; i < Slots; i++) slotButtons[i].gameObject.SetActive(false);
    }
}
