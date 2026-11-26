using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Cortina preta em cima de tudo. E ela que faz a passagem de cena:
/// escurece no menu, troca de Scene, e clareia ja dentro da arena.
/// </summary>
public class ScreenFade : MonoBehaviour
{
    [SerializeField] CanvasGroup curtain;
    [SerializeField] float speed = 1.8f;

    public void Bind(CanvasGroup group) { curtain = group; }

    void Start()
    {
        if (curtain == null) return;
        curtain.alpha = 1f;
        curtain.blocksRaycasts = false;
        StartCoroutine(To(0f));
    }

    public IEnumerator To(float target)
    {
        if (curtain == null) yield break;
        while (!Mathf.Approximately(curtain.alpha, target))
        {
            curtain.alpha = Mathf.MoveTowards(curtain.alpha, target, speed * Time.unscaledDeltaTime);
            yield return null;
        }
    }

    /// <summary>Fecha a cortina e so entao carrega a proxima cena.</summary>
    public IEnumerator LoadScene(string sceneName)
    {
        if (curtain != null) curtain.blocksRaycasts = true;
        yield return To(1f);
        SceneManager.LoadScene(sceneName);
    }
}
