using UnityEngine;

/// <summary>
/// A silhueta de um pistoleiro. A hierarquia montada pelo builder e:
///
///   Duelist        (na linha do chao -> e aqui que ele tomba)
///     Visual       (deslocado para cima; a origem cai no ombro)
///       Body       (sprite com pivo no ombro)
///       ArmPivot   (gira no saque)
///         Arm      (sprite com pivo no ombro)
///         Flash    (clarao do cano)
///
/// O bandido usa localScale.x = -1 no root, entao os mesmos angulos espelham sozinhos.
/// </summary>
public class Duelist : MonoBehaviour
{
    [SerializeField] Transform armPivot;
    [SerializeField] SpriteRenderer flash;

    const float DrawAngle = 78f;    // quanto o braco sobe ate mirar
    const float FallAngle = 82f;    // quanto o corpo tomba
    const float ArmSpeed  = 900f;   // graus por segundo
    const float FallSpeed = 240f;
    const float FlashTime = 0.14f;

    float armTarget, armCurrent;
    float fallTarget, fallCurrent;
    float flashTimer;

    public void Bind(Transform pivot, SpriteRenderer muzzle)
    {
        armPivot = pivot;
        flash = muzzle;
    }

    void Awake() { ResetPose(); }

    public void ResetPose()
    {
        armTarget = armCurrent = 0f;
        fallTarget = fallCurrent = 0f;
        flashTimer = 0f;
        if (flash != null) flash.enabled = false;
        Apply();
    }

    /// <summary>Puxa o revolver e dispara no mesmo quadro.</summary>
    public void Fire()
    {
        armTarget = armCurrent = DrawAngle;
        flashTimer = FlashTime;
        if (flash != null) flash.enabled = true;
        Apply();
    }

    public void Fall() { fallTarget = FallAngle; }

    void Update()
    {
        armCurrent  = Mathf.MoveTowards(armCurrent,  armTarget,  ArmSpeed  * Time.deltaTime);
        fallCurrent = Mathf.MoveTowards(fallCurrent, fallTarget, FallSpeed * Time.deltaTime);

        if (flashTimer > 0f)
        {
            flashTimer -= Time.deltaTime;
            if (flashTimer <= 0f && flash != null) flash.enabled = false;
        }
        Apply();
    }

    void Apply()
    {
        if (armPivot != null) armPivot.localRotation = Quaternion.Euler(0f, 0f, armCurrent);
        transform.localRotation = Quaternion.Euler(0f, 0f, fallCurrent);
    }
}
