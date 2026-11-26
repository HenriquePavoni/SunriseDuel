using System;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

/// <summary>
/// Preparo do projeto sem abrir o Editor. Roda por linha de comando:
///   Unity.exe -batchmode -quit -executeMethod SunriseDuelBootstrap.Prepare
///   Unity.exe -batchmode -quit -executeMethod SunriseDuelBootstrap.Build
/// </summary>
public static class SunriseDuelBootstrap
{
    /// <summary>
    /// Se o asset "TMP Settings" não existe, TMP_Settings.defaultFontAsset NÃO
    /// devolve null: ele estoura NullReferenceException. Por isso a checagem
    /// carrega o asset primeiro e só então olha a fonte.
    /// </summary>
    public static bool TmpIsReady()
    {
        try
        {
            TMP_Settings settings = Resources.Load<TMP_Settings>("TMP Settings");
            if (settings == null) return false;
            return TMP_Settings.defaultFontAsset != null;
        }
        catch (Exception e)
        {
            Debug.LogWarning("SUNRISE: TMP indisponível (" + e.GetType().Name + ")");
            return false;
        }
    }

    public static void Diagnose()
    {
        Debug.Log("SUNRISE-DIAG: Unity " + Application.unityVersion);
        Debug.Log("SUNRISE-DIAG: TMP pronto = " + TmpIsReady());
        Debug.Log("SUNRISE-DIAG: sprites em Assets/Sprites = " +
                  AssetDatabase.FindAssets("t:Sprite", new[] { "Assets/Sprites" }).Length);
    }

    /// <summary>Importa os recursos do TextMeshPro, se ainda faltarem.</summary>
    public static void Prepare()
    {
        Diagnose();

        if (TmpIsReady())
        {
            Debug.Log("SUNRISE-PREP: TMP já está pronto, nada a importar.");
            return;
        }

        string package = FindTmpEssentials();
        if (package == null)
        {
            Debug.LogError("SUNRISE-PREP: não achei TMP Essential Resources.unitypackage.");
            return;
        }

        Debug.Log("SUNRISE-PREP: importando " + package);
        string how = ImportPackageFile(package);
        Debug.Log("SUNRISE-PREP: importado via " + how);

        AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
        Debug.Log("SUNRISE-PREP: fim. TMP pronto = " + TmpIsReady());
    }

    /// <summary>Monta as duas cenas. Roda depois do Prepare.</summary>
    public static void Build()
    {
        Diagnose();
        SunriseDuelBuilder.BuildAllCore();
        Debug.Log("SUNRISE-BUILD: concluído.");
    }

    /// <summary>Monta as cenas e já gera o executável, numa sessão só.</summary>
    public static void All()
    {
        Build();
        BuildWindows();
    }

    /// <summary>Gera o executável do Windows a partir das duas cenas.</summary>
    public static void BuildWindows()
    {
        PlayerSettings.productName = "Sunrise Duel";
        PlayerSettings.companyName = "Trabalho de Jogos";
        PlayerSettings.defaultScreenWidth = 1280;
        PlayerSettings.defaultScreenHeight = 720;
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.runInBackground = true;

        Texture2D icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Sprites/icon.png");
        if (icon != null)
        {
            // O array precisa ter exatamente um item por tamanho que o Unity pede.
            // Mandar um só faz o Unity descartar tudo, sem reclamar.
            int[] sizes = PlayerSettings.GetIconSizes(NamedBuildTarget.Standalone, IconKind.Any);
            Texture2D[] icons = new Texture2D[sizes.Length];
            for (int i = 0; i < icons.Length; i++) icons[i] = icon;

            PlayerSettings.SetIcons(NamedBuildTarget.Standalone, icons, IconKind.Any);
            AssetDatabase.SaveAssets();

            Texture2D[] check = PlayerSettings.GetIcons(NamedBuildTarget.Standalone, IconKind.Any);
            int applied = 0;
            foreach (Texture2D t in check) if (t != null) applied++;
            Debug.Log("SUNRISE-PLAYER: ícone em " + applied + " de " + sizes.Length + " tamanhos.");
        }
        else Debug.LogWarning("SUNRISE-PLAYER: icon.png não encontrado.");

        string root = Path.GetDirectoryName(Application.dataPath) ?? ".";
        string dir = Path.Combine(root, "Build", "Windows");
        Directory.CreateDirectory(dir);

        UnityEditor.Build.Reporting.BuildReport report = BuildPipeline.BuildPlayer(
            new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/MenuScene.unity", "Assets/Scenes/GameScene.unity" },
                locationPathName = Path.Combine(dir, "SunriseDuel.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            });

        UnityEditor.Build.Reporting.BuildSummary summary = report.summary;
        Debug.Log("SUNRISE-PLAYER: resultado=" + summary.result +
                  " erros=" + summary.totalErrors +
                  " tamanho=" + (summary.totalSize / (1024 * 1024)) + "MB" +
                  " saida=" + summary.outputPath);
    }

    // ------------------------------------------------------------------

    static string FindTmpEssentials()
    {
        string[] candidates =
        {
            "Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage",
            "Packages/com.unity.textmeshpro/Package Resources/TMP Essential Resources.unitypackage"
        };

        foreach (string path in candidates)
            if (File.Exists(path)) return path;

        // no Unity 6 o pacote vive no cache, com hash no nome da pasta
        string cache = Path.Combine(
            Path.GetDirectoryName(Application.dataPath) ?? ".", "Library/PackageCache");

        if (Directory.Exists(cache))
        {
            string[] found = Directory.GetFiles(
                cache, "TMP Essential Resources.unitypackage", SearchOption.AllDirectories);
            if (found.Length > 0) return found[0];
        }
        return null;
    }

    /// <summary>
    /// A forma de importar um .unitypackage mudou entre versões do Unity, e a
    /// variante que espera terminar é interna. Tentamos em ordem de preferência.
    /// </summary>
    static string ImportPackageFile(string package)
    {
        // 1) interna e síncrona: a melhor para batchmode
        MethodInfo immediate = typeof(AssetDatabase).GetMethod(
            "ImportPackageImmediately",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public,
            null, new[] { typeof(string) }, null);
        if (immediate != null)
        {
            immediate.Invoke(null, new object[] { package });
            return "AssetDatabase.ImportPackageImmediately";
        }

        // 2) API nova do Unity 6
        foreach (string name in new[]
                 {
                     "UnityEditor.AssetPackage.Package, UnityEditor",
                     "UnityEditor.AssetPackage.Package, UnityEditor.CoreModule"
                 })
        {
            Type type = Type.GetType(name);
            MethodInfo import = type?.GetMethod("Import",
                BindingFlags.Static | BindingFlags.Public,
                null, new[] { typeof(string), typeof(bool) }, null);
            if (import != null)
            {
                import.Invoke(null, new object[] { package, false });
                return "AssetPackage.Package.Import";
            }
        }

        // 3) caminho antigo, marcado como obsoleto mas ainda funcional
#pragma warning disable 618
        AssetDatabase.ImportPackage(package, false);
#pragma warning restore 618
        return "AssetDatabase.ImportPackage (obsoleto)";
    }
}
