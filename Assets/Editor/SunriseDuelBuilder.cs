using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

/// <summary>
/// Monta as duas cenas do jogo por codigo, em vez de pedir para voce arrastar
/// cinquenta objetos no Inspector. Menu > Sunrise Duel > Montar cenas.
/// Pode rodar quantas vezes quiser: ele refaz as cenas do zero.
/// </summary>
public static class SunriseDuelBuilder
{
    // ---- medidas do palco, em unidades do mundo ----
    const float GroundY   = -2.2f;
    const float DuelistX  = 5.2f;
    const float CowboyPPU = 350f;

    // o pivo dos tres sprites do pistoleiro e o ombro; assim corpo, braco e
    // clarao se encaixam sozinhos so por ficarem na mesma posicao
    static readonly Vector2 ShoulderPivot = new Vector2(0.58462f, 0.72f);

    // distancia do ombro ate a sola da bota, para plantar o boneco no chao
    const float FeetOffset = (0.72f - 0.01f) * (1200f / CowboyPPU);

    const string ScenesDir     = "Assets/Scenes";
    const string MenuScenePath = ScenesDir + "/MenuScene.unity";
    const string GameScenePath = ScenesDir + "/GameScene.unity";

    static readonly Color Night = new Color32(0x1b, 0x10, 0x33, 0xff);
    static readonly Color Sun   = new Color32(0xff, 0xd1, 0x66, 0xff);
    static readonly Color Dust  = new Color32(0xf5, 0xe6, 0xc8, 0xff);
    static readonly Color Faint = new Color(0.96f, 0.90f, 0.78f, 0.62f);

    [MenuItem("Sunrise Duel/Montar cenas", false, 0)]
    public static void BuildAll()
    {
        if (!SunriseDuelBootstrap.TmpIsReady())
        {
            EditorUtility.DisplayDialog(
                "Falta o TextMeshPro",
                "Abra Window > TextMeshPro > Import TMP Essential Resources, " +
                "espere terminar e rode 'Montar cenas' de novo.",
                "Entendi");
            return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        BuildAllCore();
    }

    /// <summary>
    /// O mesmo trabalho, sem nenhuma janela: e por aqui que o batchmode entra
    /// (Unity.exe -executeMethod SunriseDuelBuilder.BuildAllCore).
    /// </summary>
    public static void BuildAllCore()
    {
        if (!SunriseDuelBootstrap.TmpIsReady())
            Debug.LogWarning("Sunrise Duel: TMP sem fonte padrão; os textos podem sair vazios.");

        ConfigureSprites();

        if (!AssetDatabase.IsValidFolder(ScenesDir))
            AssetDatabase.CreateFolder("Assets", "Scenes");

        BuildMenuScene();
        BuildGameScene();

        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(MenuScenePath, true),
            new EditorBuildSettingsScene(GameScenePath, true)
        };

        AssetDatabase.SaveAssets();
        EditorSceneManager.OpenScene(MenuScenePath);

        Debug.Log("Sunrise Duel: cenas montadas. Aperte Play com a MenuScene aberta.");
    }

    [MenuItem("Sunrise Duel/Só reimportar sprites", false, 20)]
    public static void ConfigureSprites()
    {
        ConfigureSprite("cowboy_body",  CowboyPPU, ShoulderPivot);
        ConfigureSprite("cowboy_arm",   CowboyPPU, ShoulderPivot);
        ConfigureSprite("muzzle_flash", CowboyPPU, ShoulderPivot);
        ConfigureSprite("cactus",       360f, new Vector2(0.5f, 0f));
        ConfigureSprite("sky",          100f, new Vector2(0.5f, 0.5f));
        ConfigureSprite("sun",          150f, new Vector2(0.5f, 0.5f));
        ConfigureSprite("ground",       100f, new Vector2(0.5f, 1f));
        ConfigureSprite("ridge_far",     80f, new Vector2(0.5f, 0f));
        ConfigureSprite("ridge_near",    80f, new Vector2(0.5f, 0f));

        // as bordas de 30px ficam intactas ao esticar: e assim que o canto
        // arredondado do botao continua redondo em qualquer tamanho
        ConfigureSprite("round_button", 100f, new Vector2(0.5f, 0.5f),
                        new Vector4(30f, 30f, 30f, 30f));

        ConfigureIcon("icon");
        AssetDatabase.Refresh();
    }

    /// <summary>O ícone do jogo entra como textura comum, não como sprite.</summary>
    static void ConfigureIcon(string file)
    {
        string path = "Assets/Sprites/" + file + ".png";
        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) { Debug.LogError("Sunrise Duel: não achei " + path); return; }

        importer.textureType = TextureImporterType.Default;
        importer.isReadable = true;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.SaveAndReimport();
    }

    static void ConfigureSprite(string file, float pixelsPerUnit, Vector2 pivot,
                                Vector4 border = default)
    {
        string path = "Assets/Sprites/" + file + ".png";
        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null)
        {
            Debug.LogError("Sunrise Duel: não achei " + path);
            return;
        }

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = pixelsPerUnit;
        importer.filterMode = FilterMode.Bilinear;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.textureCompression = TextureImporterCompression.Uncompressed;

        TextureImporterSettings settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteAlignment = (int)SpriteAlignment.Custom;
        settings.spritePivot = pivot;
        settings.spriteMeshType = SpriteMeshType.FullRect;
        settings.spriteBorder = border;
        importer.SetTextureSettings(settings);

        importer.SaveAndReimport();
    }

    // ==================================================================
    // Cena inicial
    // ==================================================================

    static void BuildMenuScene()
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        MakeCamera();
        MakeBackdrop();
        MakeDuelist("Duelist Player", -DuelistX, false);
        MakeDuelist("Duelist Bot", DuelistX, true);

        Canvas canvas = MakeCanvas("Menu Canvas");
        MenuController controller = new GameObject("Menu").AddComponent<MenuController>();

        // painel escuro sob o cartão inteiro: sem ele o texto claro some no céu
        Scrim(canvas.transform, "Menu Scrim", new Vector2(1300, 950), new Vector2(0, -10), 0.62f);

        Outline(AutoSize(Text(canvas.transform, "Title", "Sunrise Duel", 150, FontStyles.Bold, Sun,
                     TextAlignmentOptions.Center, new Vector2(1180, 175), new Vector2(0, 350)),
                     80f, 150f), 0.3f);

        Outline(AutoSize(Text(canvas.transform, "Tagline", "Ao amanhecer, quem saca primeiro escreve o final.",
                     38, FontStyles.Italic, Faint, TextAlignmentOptions.Center,
                     new Vector2(1180, 52), new Vector2(0, 232)), 24f, 38f), 0.16f);

        const string gold = "#FFD166";
        string rules =
            "<color=" + gold + "><b>Como se joga</b></color>   Espere a contagem de 3 segundos. " +
            "Quando SAQUE! aparecer, aperte Espaço antes do bandido.\n\n" +
            "<color=" + gold + "><b>Regra do duelo</b></color>   Um tiro por round. " +
            "Puxar o gatilho antes do sinal entrega o round de bandeja.\n\n" +
            "<color=" + gold + "><b>Objetivo</b></color>   Melhor de 5. Três rounds vencem o duelo, " +
            "e o seu melhor tempo fica gravado.\n\n" +
            "<color=" + gold + "><b>O bandido</b></color>   Fica mais rápido a cada round, " +
            "e o sinal nunca vem na mesma hora.";

        TMP_Text rulesLabel = Text(canvas.transform, "Rules", rules, 30, FontStyles.Normal, Dust,
                                   TextAlignmentOptions.TopLeft, new Vector2(1120, 400), new Vector2(0, 0));

        // o auto-ajuste é o que impede o texto de vazar por cima do botão:
        // se não couber no retângulo, a fonte encolhe em vez de transbordar
        rulesLabel.enableAutoSizing = true;
        rulesLabel.fontSizeMin = 16f;
        rulesLabel.fontSizeMax = 30f;
        rulesLabel.lineSpacing = 4f;
        rulesLabel.paragraphSpacing = 8f;
        Outline(rulesLabel, 0.14f);

        Button start = MakeButton(canvas.transform, "Start Button", "Começar o duelo",
                                  new Vector2(0, -285), new Vector2(440, 92), 38);
        UnityEventTools.AddPersistentListener(start.onClick, new UnityAction(controller.StartDuel));

        Outline(Text(canvas.transform, "Touch Hint",
                     "No celular, toque na tela para sacar. A tecla M silencia o som.",
                     24, FontStyles.Normal, new Color(0.96f, 0.90f, 0.78f, 0.6f),
                     TextAlignmentOptions.Center, new Vector2(1150, 40), new Vector2(0, -380)), 0.14f);

        controller.Bind(MakeFadeCurtain(canvas.transform));

        EditorSceneManager.SaveScene(scene, MenuScenePath);
    }

    // ==================================================================
    // Cena do duelo
    // ==================================================================

    static void BuildGameScene()
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        MakeCamera();
        MakeBackdrop();

        Duelist player = MakeDuelist("Duelist Player", -DuelistX, false);
        Duelist bot = MakeDuelist("Duelist Bot", DuelistX, true);

        WorldLabel("Player Nameplate", "Você", -DuelistX);
        TMP_Text botName = WorldLabel("Bot Nameplate", "O Bandido", DuelistX);

        GameObject sfxGo = new GameObject("Sfx");
        sfxGo.AddComponent<AudioSource>();
        SfxKit sfx = sfxGo.AddComponent<SfxKit>();

        Canvas canvas = MakeCanvas("Game Canvas");
        DuelGame game = new GameObject("Duel Game").AddComponent<DuelGame>();

        // faixa escura no topo: o céu clareia muito embaixo do sol e o HUD
        // claro sumia em cima dele
        TopBand(canvas.transform, 230f, 0.5f);

        // logo depois da faixa, entao o clarão do tiro cobre tudo menos o HUD
        GameObject flashGo = Panel(canvas.transform, "Screen Flash", Color.white);
        CanvasGroup flashGroup = flashGo.AddComponent<CanvasGroup>();
        flashGroup.alpha = 0f;
        flashGroup.blocksRaycasts = false;
        flashGroup.interactable = false;

        Vector2 topLeft = new Vector2(0f, 1f);
        Vector2 topCenter = new Vector2(0.5f, 1f);
        Vector2 topRight = new Vector2(1f, 1f);

        TMP_Text tallyPlayer = Outline(Text(canvas.transform, "Tally Player", "0", 66, FontStyles.Bold, Dust,
            TextAlignmentOptions.Center, new Vector2(100, 80), topLeft, topLeft, new Vector2(50, -40)));
        Outline(Text(canvas.transform, "Tally Separator", "–", 52, FontStyles.Normal, Faint,
            TextAlignmentOptions.Center, new Vector2(50, 80), topLeft, topLeft, new Vector2(150, -40)));
        TMP_Text tallyBot = Outline(Text(canvas.transform, "Tally Bot", "0", 66, FontStyles.Bold, Dust,
            TextAlignmentOptions.Center, new Vector2(100, 80), topLeft, topLeft, new Vector2(200, -40)));

        TMP_Text counterValue = Outline(Text(canvas.transform, "Counter Value", "", 110, FontStyles.Bold, Dust,
            TextAlignmentOptions.Center, new Vector2(420, 130), topCenter, topCenter, new Vector2(0, -30)), 0.28f);

        Bar(canvas.transform, "Counter Track", new Color(0f, 0f, 0f, 0.42f), new Vector2(0, -168));

        Image fill = Bar(canvas.transform, "Counter Fill", Sun, new Vector2(0, -168));
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        fill.fillOrigin = (int)Image.OriginHorizontal.Left;
        fill.fillAmount = 0f;

        TMP_Text roundLabel = Outline(Text(canvas.transform, "Round Label", "Melhor de 5", 32,
            FontStyles.Normal, Dust, TextAlignmentOptions.Right,
            new Vector2(560, 44), topRight, topRight, new Vector2(-40, -42)), 0.16f);

        TMP_Text bestLabel = Outline(Text(canvas.transform, "Best Label", "Recorde: ainda nenhum", 30,
            FontStyles.Normal, new Color(1f, 0.85f, 0.5f, 1f), TextAlignmentOptions.Right,
            new Vector2(560, 44), topRight, topRight, new Vector2(-40, -92)), 0.16f);

        GameObject calloutGo = new GameObject("Callout", typeof(RectTransform), typeof(CanvasGroup));
        RectTransform calloutRect = calloutGo.GetComponent<RectTransform>();
        calloutRect.SetParent(canvas.transform, false);
        Stretch(calloutRect);
        CanvasGroup calloutGroup = calloutGo.GetComponent<CanvasGroup>();
        calloutGroup.alpha = 0f;
        calloutGroup.blocksRaycasts = false;

        // o anúncio cai bem no meio da tela, onde o sol é mais claro.
        // o painel é maior que os retângulos de texto em toda volta
        Scrim(calloutGo.transform, "Callout Scrim", new Vector2(1540, 340), new Vector2(0, 5), 0.58f);

        TMP_Text calloutHeadline = Outline(AutoSize(Text(calloutGo.transform, "Headline", "", 120,
            FontStyles.Bold, Dust, TextAlignmentOptions.Center,
            new Vector2(1400, 180), new Vector2(0, 50)), 40f, 120f), 0.3f);

        TMP_Text calloutDetail = Outline(AutoSize(Text(calloutGo.transform, "Detail", "", 42,
            FontStyles.Normal, Dust, TextAlignmentOptions.Center,
            new Vector2(1300, 70), new Vector2(0, -60)), 22f, 42f), 0.16f);

        TMP_Text prompt = Outline(Text(canvas.transform, "Prompt", "Espaço para sacar", 30, FontStyles.Normal,
            new Color(0.96f, 0.90f, 0.78f, 0.75f), TextAlignmentOptions.Center,
            new Vector2(900, 50), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 45)), 0.16f);

        GameObject overPanel = Panel(canvas.transform, "Over Panel", new Color(0.04f, 0.01f, 0.06f, 0.88f));
        TMP_Text overHeadline = AutoSize(Text(overPanel.transform, "Over Headline", "", 96,
            FontStyles.Bold, Sun, TextAlignmentOptions.Center,
            new Vector2(1500, 140), new Vector2(0, 150)), 44f, 96f);

        TMP_Text overDetail = AutoSize(Text(overPanel.transform, "Over Detail", "", 40,
            FontStyles.Normal, Dust, TextAlignmentOptions.Center,
            new Vector2(1200, 120), new Vector2(0, 30)), 22f, 40f);

        Button again = MakeButton(overPanel.transform, "Again Button", "Duelar de novo",
                                  new Vector2(0, -110), new Vector2(440, 88), 38);
        UnityEventTools.AddPersistentListener(again.onClick, new UnityAction(game.PlayAgain));

        Button toMenu = MakeButton(overPanel.transform, "Menu Button", "Voltar ao menu",
                                   new Vector2(0, -215), new Vector2(440, 74), 30);
        UnityEventTools.AddPersistentListener(toMenu.onClick, new UnityAction(game.BackToMenu));
        overPanel.SetActive(false);

        MakeFadeCurtain(canvas.transform);

        game.player = player;
        game.bot = bot;
        game.sfx = sfx;
        game.screenFlash = flashGroup;
        game.counterValue = counterValue;
        game.counterFill = fill;
        game.tallyPlayer = tallyPlayer;
        game.tallyBot = tallyBot;
        game.roundLabel = roundLabel;
        game.bestLabel = bestLabel;
        game.botNameLabel = botName;
        game.promptLabel = prompt;
        game.calloutGroup = calloutGroup;
        game.calloutHeadline = calloutHeadline;
        game.calloutDetail = calloutDetail;
        game.overPanel = overPanel;
        game.overHeadline = overHeadline;
        game.overDetail = overDetail;

        EditorSceneManager.SaveScene(scene, GameScenePath);
    }

    // ==================================================================
    // Peças do cenário
    // ==================================================================

    static void MakeCamera()
    {
        GameObject go = new GameObject("Main Camera");
        go.tag = "MainCamera";
        go.transform.position = new Vector3(0f, 0f, -10f);

        Camera cam = go.AddComponent<Camera>();
        cam.orthographic = true;
        cam.orthographicSize = 5f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Night;

        go.AddComponent<AudioListener>();
    }

    static void MakeBackdrop()
    {
        SpriteAt("Sky",          "sky",        new Vector3(0f, 0.5f, 0f),    -100, new Vector3(320f, 2.4f, 1f));
        SpriteAt("Sun",          "sun",        new Vector3(0f, -0.3f, 0f),    -90, Vector3.one);
        SpriteAt("Ridge Far",    "ridge_far",  new Vector3(0f, GroundY, 0f),  -80, Vector3.one);
        SpriteAt("Ridge Near",   "ridge_near", new Vector3(0f, GroundY, 0f),  -70, Vector3.one);
        SpriteAt("Ground",       "ground",     new Vector3(0f, GroundY, 0f),  -60, new Vector3(320f, 2f, 1f));
        SpriteAt("Cactus Left",  "cactus",     new Vector3(-7.6f, GroundY, 0f), -50, new Vector3(0.9f, 0.9f, 1f));
        SpriteAt("Cactus Right", "cactus",     new Vector3(7.4f, GroundY, 0f),  -50, new Vector3(1.15f, 1.15f, 1f));
    }

    static void SpriteAt(string name, string file, Vector3 position, int order, Vector3 scale)
    {
        GameObject go = new GameObject(name);
        go.transform.position = position;
        go.transform.localScale = scale;

        SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = LoadSprite(file);
        renderer.sortingOrder = order;
    }

    static Sprite LoadSprite(string file)
    {
        string path = "Assets/Sprites/" + file + ".png";
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (sprite == null) Debug.LogError("Sunrise Duel: sprite ausente -> " + path);
        return sprite;
    }

    /// <summary>
    /// Root na linha do chão (é nele que o pistoleiro tomba), Visual deslocado
    /// para cima de modo que a origem caia exatamente no ombro.
    /// </summary>
    static Duelist MakeDuelist(string name, float x, bool mirrored)
    {
        GameObject root = new GameObject(name);
        root.transform.position = new Vector3(x, GroundY, 0f);
        root.transform.localScale = new Vector3(mirrored ? -1f : 1f, 1f, 1f);

        GameObject visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform, false);
        visual.transform.localPosition = new Vector3(0f, FeetOffset, 0f);

        SpriteRenderer body = visual.AddComponent<SpriteRenderer>();
        body.sprite = LoadSprite("cowboy_body");
        body.sortingOrder = 10;

        GameObject armPivot = new GameObject("Arm Pivot");
        armPivot.transform.SetParent(visual.transform, false);

        GameObject arm = new GameObject("Arm");
        arm.transform.SetParent(armPivot.transform, false);
        SpriteRenderer armRenderer = arm.AddComponent<SpriteRenderer>();
        armRenderer.sprite = LoadSprite("cowboy_arm");
        armRenderer.sortingOrder = 11;

        GameObject flash = new GameObject("Muzzle Flash");
        flash.transform.SetParent(armPivot.transform, false);
        SpriteRenderer flashRenderer = flash.AddComponent<SpriteRenderer>();
        flashRenderer.sprite = LoadSprite("muzzle_flash");
        flashRenderer.sortingOrder = 12;
        flashRenderer.enabled = false;

        Duelist duelist = root.AddComponent<Duelist>();
        duelist.Bind(armPivot.transform, flashRenderer);
        return duelist;
    }

    static TMP_Text WorldLabel(string name, string content, float x)
    {
        GameObject go = new GameObject(name);
        go.transform.position = new Vector3(x, GroundY - 0.55f, 0f);

        TextMeshPro label = go.AddComponent<TextMeshPro>();
        label.text = content;
        label.fontSize = 3.2f;
        label.alignment = TextAlignmentOptions.Center;
        label.color = new Color(0.96f, 0.90f, 0.78f, 0.9f);
        label.rectTransform.sizeDelta = new Vector2(6f, 1f);
        Outline(label, 0.18f);

        MeshRenderer renderer = go.GetComponent<MeshRenderer>();
        if (renderer != null) renderer.sortingOrder = 20;
        return label;
    }

    // ==================================================================
    // Peças de UI
    // ==================================================================

    static Canvas MakeCanvas(string name)
    {
        GameObject go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        CanvasScaler scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        GameObject events = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
        events.AddComponent<InputSystemUIInputModule>();
#else
        events.AddComponent<StandaloneInputModule>();
#endif
        return canvas;
    }

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    static GameObject Panel(Transform parent, string name, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        Stretch(rect);

        Image image = go.GetComponent<Image>();
        image.color = color;
        return go;
    }

    static Image Bar(Transform parent, string name, Color color, Vector2 position)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0.5f, 1f);
        rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.sizeDelta = new Vector2(320f, 7f);
        rect.anchoredPosition = position;

        Image image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    /// <summary>
    /// Contorno escuro no texto. O céu do amanhecer é claro embaixo, e branco
    /// ou dourado em cima dele some; o contorno garante a leitura em qualquer
    /// ponto do fundo, sem precisar mudar a cor da fonte.
    /// </summary>
    static TMP_Text Outline(TMP_Text label, float width = 0.22f)
    {
        label.outlineColor = new Color32(0, 0, 0, 225);
        label.outlineWidth = width;
        return label;
    }

    /// <summary>
    /// Prende o texto dentro do próprio retângulo: se não couber, a fonte
    /// encolhe. É o que garante que o painel escuro atrás dele cubra tudo,
    /// já que o painel é dimensionado pelo retângulo.
    /// </summary>
    static TMP_Text AutoSize(TMP_Text label, float min, float max)
    {
        label.enableAutoSizing = true;
        label.fontSizeMin = min;
        label.fontSizeMax = max;
        return label;
    }

    /// <summary>Faixa escura colada no topo, atrás do HUD.</summary>
    static void TopBand(Transform parent, float height, float alpha)
    {
        GameObject go = new GameObject("HUD Scrim", typeof(RectTransform), typeof(Image));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.offsetMin = new Vector2(0f, -height);
        rect.offsetMax = Vector2.zero;

        Image image = go.GetComponent<Image>();
        image.color = new Color(0.03f, 0.01f, 0.05f, alpha);
        image.raycastTarget = false;
    }

    /// <summary>Retângulo escuro de cantos redondos, para assentar um bloco de texto.</summary>
    static void Scrim(Transform parent, string name, Vector2 size, Vector2 position, float alpha)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;

        Image image = go.GetComponent<Image>();
        image.color = new Color(0.03f, 0.01f, 0.05f, alpha);
        image.raycastTarget = false;

        Sprite rounded = LoadSprite("round_button");
        if (rounded != null)
        {
            image.sprite = rounded;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 0.5f;
        }
    }

    /// <summary>Texto centrado no canvas, posicionado pelo centro.</summary>
    static TMP_Text Text(Transform parent, string name, string content, float size,
                         FontStyles style, Color color, TextAlignmentOptions align,
                         Vector2 rectSize, Vector2 position)
    {
        Vector2 center = new Vector2(0.5f, 0.5f);
        return Text(parent, name, content, size, style, color, align, rectSize, center, center, position);
    }

    /// <summary>Texto ancorado num canto do canvas.</summary>
    static TMP_Text Text(Transform parent, string name, string content, float size,
                         FontStyles style, Color color, TextAlignmentOptions align,
                         Vector2 rectSize, Vector2 anchor, Vector2 pivot, Vector2 anchoredPosition)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.sizeDelta = rectSize;
        rect.anchoredPosition = anchoredPosition;

        TextMeshProUGUI label = go.AddComponent<TextMeshProUGUI>();
        label.text = content;
        label.fontSize = size;
        label.fontStyle = style;
        label.color = color;
        label.alignment = align;
        label.raycastTarget = false;
        return label;
    }

    static Button MakeButton(Transform parent, string name, string caption,
                             Vector2 position, Vector2 size, float fontSize)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;

        Image background = go.GetComponent<Image>();
        background.color = Sun;

        Sprite rounded = LoadSprite("round_button");
        if (rounded != null)
        {
            background.sprite = rounded;
            background.type = Image.Type.Sliced;   // estica o miolo, preserva os cantos
            background.pixelsPerUnitMultiplier = 1f;
        }

        Button button = go.GetComponent<Button>();
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1f, 0.97f, 0.84f);
        colors.pressedColor = new Color(0.85f, 0.72f, 0.4f);
        button.colors = colors;

        TMP_Text label = Text(go.transform, "Label", caption, fontSize, FontStyles.Bold,
            new Color32(0x1a, 0x07, 0x10, 0xff), TextAlignmentOptions.Center, size, Vector2.zero);
        Stretch(label.rectTransform);

        return button;
    }

    static ScreenFade MakeFadeCurtain(Transform parent)
    {
        GameObject go = Panel(parent, "Fade Curtain", Color.black);
        go.GetComponent<Image>().raycastTarget = false;
        go.transform.SetAsLastSibling();

        CanvasGroup group = go.AddComponent<CanvasGroup>();
        group.alpha = 1f;
        group.blocksRaycasts = false;

        ScreenFade fade = new GameObject("Screen Fade").AddComponent<ScreenFade>();
        fade.Bind(group);
        return fade;
    }
}
