using UnityEngine;
using UnityEngine.InputSystem;

// Камера по их Camera.MoveCamera (в ветке "следуем за TargetPos", то есть
// не свободный полёт редактора, а именно режим игрока):
//   1. курсор мышью подтягивает камеру к себе — "взгляд вперёд" (их offset
//      считался от центра экрана, X и Y с разной чувствительностью: по
//      вертикали сильнее, чем по горизонтали);
//   2. чем дальше курсор от центра, тем шире зум — Lerp(ближний, дальний,
//      |offset|/maxLookAhead), у них так же через GetZoomAmount;
//   3. Shake — перлин-шум, СКЛАДЫВАЕТСЯ прямо в позицию камеры (их
//      Translate(vector + ShakePosition)): после сильной тряски камера не
//      возвращается ровно в ту же точку, а чуть «уезжает» — их баг/фича,
//      воспроизведена намеренно.
public class CameraFollow2D : MonoBehaviour
{
    [Header("Цель")]
    public Transform target;
    public Vector2 offset = new Vector2(0f, 0.6f);
    public float moveSmooth = 8f;
    public float moveSmoothY = 3.5f;

    [Header("Взгляд за курсором")]
    public bool mouseLook = true;
    public float maxLookAhead = 3.5f;     // мировых юнитов — их OffsetAmount
    public float lookAheadSmooth = 6f;

    [Header("Зум от того, куда смотрим")]
    public bool dynamicZoom = true;
    public float minOrthoSize = 5f;       // курсор у персонажа — их DefaultZoom
    public float maxOrthoSize = 7f;       // курсор у края экрана — их MinZoom (зум-аут)
    public float zoomSmooth = 8f;

    // Сюжетные сцены: без взгляда за курсором, ровный зум.
    [System.NonSerialized] public bool cinematic;
    public float cinematicSize = 5.6f;

    Camera cam;
    Vector3 basePos;
    Vector2 currentOffset;
    Vector2 offsetVel;
    float shake;
    float shakeTimer;

    // Пиксельный режим: вся сцена рендерится в 640×360 «игровых пикселей» (32 на метр)
    // и увеличивается целиком (×3 на 1080p, ×4 на 1440p). Повёрнутые руки-ноги при
    // этом ложатся в ту же пиксельную сетку. Зум тогда не трогаем — им управляет
    // Pixel Perfect Camera.
    UnityEngine.Rendering.Universal.PixelPerfectCamera ppc;

    void Awake()
    {
        cam = GetComponent<Camera>();
        basePos = transform.position;
        if (Skins.PixelMode)
        {
            ppc = GetComponent<UnityEngine.Rendering.Universal.PixelPerfectCamera>()
                  ?? gameObject.AddComponent<UnityEngine.Rendering.Universal.PixelPerfectCamera>();
            ppc.assetsPPU = 32;
            ppc.refResolutionX = 640;
            ppc.refResolutionY = 360;
            ppc.gridSnapping = UnityEngine.Rendering.Universal.PixelPerfectCamera.GridSnapping.UpscaleRenderTexture;
            ppc.cropFrame = UnityEngine.Rendering.Universal.PixelPerfectCamera.CropFrame.None;
        }
    }

    // Разовая тряска — вызывать при взрыве/ударе. Складывается с предыдущей,
    // не перезаписывает: два взрыва подряд трясут сильнее одного.
    public void Shake(float amount) => shake = Mathf.Max(shake, amount);

    void LateUpdate()
    {
        if (!target) return;
        float dt = Time.deltaTime;

        Vector2 wantOffset = Vector2.zero;
        if (mouseLook && !cinematic && Mouse.current != null && cam != null && CursorInGame())
        {
            Vector2 mp = Mouse.current.position.ReadValue();
            Vector2 fromCenter = new Vector2(
                (mp.x - Screen.width * 0.5f) / (Screen.width * 0.4f),
                (mp.y - Screen.height * 0.5f) / (Screen.height * 0.3f));
            if (fromCenter.sqrMagnitude > 1f) fromCenter.Normalize();
            wantOffset = fromCenter * maxLookAhead;
        }
        currentOffset = Vector2.SmoothDamp(currentOffset, wantOffset, ref offsetVel, 1f / lookAheadSmooth);

        Vector3 wanted = new Vector3(target.position.x + offset.x + currentOffset.x,
                                     target.position.y + offset.y + currentOffset.y,
                                     basePos.z);
        // По вертикали камера мягче: иначе шаги (подскок корпуса) трясут кадр.
        basePos.x = Mathf.Lerp(basePos.x, wanted.x, 1f - Mathf.Exp(-moveSmooth * dt));
        basePos.y = Mathf.Lerp(basePos.y, wanted.y, 1f - Mathf.Exp(-moveSmoothY * dt));
        basePos.z = wanted.z;
        basePos += ShakeOffset(dt);     // дрейфует вместе с позицией — как у них
        transform.position = basePos;

        if (ppc) return;     // размер кадра ведёт Pixel Perfect Camera
        if (cinematic && cam != null && cam.orthographic)
            cam.orthographicSize = Mathf.Lerp(cam.orthographicSize, cinematicSize, 1f - Mathf.Exp(-zoomSmooth * dt));
        else if (dynamicZoom && cam != null && cam.orthographic)
        {
            float t = Mathf.Clamp01(currentOffset.magnitude / Mathf.Max(0.01f, maxLookAhead));
            float wantZoom = Mathf.Lerp(minOrthoSize, maxOrthoSize, t);
            cam.orthographicSize = Mathf.Lerp(cam.orthographicSize, wantZoom, 1f - Mathf.Exp(-zoomSmooth * dt));
        }
    }

    // Курсор над окном игры и окно в фокусе — иначе (свернули, мышь на другом
    // мониторе) камера не должна уезжать за ним.
    public static bool CursorInGame()
    {
        if (!Application.isFocused || Mouse.current == null) return false;
        Vector2 mp = Mouse.current.position.ReadValue();
        return mp.x >= 0f && mp.y >= 0f && mp.x <= Screen.width && mp.y <= Screen.height;
    }

    Vector3 ShakeOffset(float dt)
    {
        if (shake < 0.01f) { shakeTimer = 0f; return Vector3.zero; }
        shakeTimer += dt * 5f;
        float nx = Mathf.PerlinNoise(shakeTimer, 0f) - 0.5f;
        float ny = Mathf.PerlinNoise(shakeTimer, 100f) - 0.5f;
        Vector3 result = new Vector3(nx, ny, 0f) * shake * 2f;
        shake = Mathf.Lerp(shake, 0f, dt * 2f);
        return result;
    }
}
