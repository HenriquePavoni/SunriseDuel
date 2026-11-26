using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// O jogo inteiro usa uma tecla so, entao a leitura de input mora aqui.
/// As diretivas #if deixam o mesmo arquivo compilar tanto no Input System novo
/// quanto no Input Manager antigo, sem precisar trocar nada no Player Settings.
/// </summary>
public static class DuelInput
{
    /// <summary>Espaço, clique ou toque: sacar.</summary>
    public static bool FirePressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.spaceKey.wasPressedThisFrame) return true;

        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame) return true;

        Touchscreen touch = Touchscreen.current;
        if (touch != null && touch.primaryTouch.press.wasPressedThisFrame) return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Space)) return true;
        if (Input.GetMouseButtonDown(0)) return true;
#endif
        return false;
    }

    /// <summary>
    /// Só teclado. Em telas que têm botão, o clique pertence ao botão: se o
    /// jogo também reagisse ao mouse, o mouse-down fecharia o painel antes do
    /// mouse-up completar o clique, e o botão nunca dispararia.
    /// </summary>
    public static bool SubmitPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null &&
            (keyboard.spaceKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame))
            return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return)) return true;
#endif
        return false;
    }

    /// <summary>Tecla M: liga e desliga o som.</summary>
    public static bool MutePressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.mKey.wasPressedThisFrame) return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.M)) return true;
#endif
        return false;
    }
}
