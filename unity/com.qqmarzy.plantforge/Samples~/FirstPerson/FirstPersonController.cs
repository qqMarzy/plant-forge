// ============================================================================
//  Игрок от первого лица: ходьба, бег, прыжок, приседание, обзор мышью или
//  геймпадом. CharacterController + камера-ребёнок на уровне глаз.
//
//  Клавиатура и мышь:  WASD / стрелки — ходить, Shift — бег, Пробел — прыжок,
//                      C или Ctrl — присесть, мышь — смотреть, Esc — отпустить
//                      курсор (щелчок по окну игры — снова захватить).
//  Геймпад:            левый стик — ходить (нажать — бег), правый — смотреть,
//                      A / крест — прыжок, B / круг — присесть.
//  Работает и с новой системой ввода (Input System), и со старой.
// ============================================================================
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace PlantForge.Samples
{
    [RequireComponent(typeof(CharacterController))]
    [AddComponentMenu("Игрок/Игрок от первого лица")]
    public class FirstPersonController : MonoBehaviour
    {
        [Header("Камера")]
        [Tooltip("Камера-ребёнок на уровне глаз. Пусто — найдётся среди детей")] public Camera cam;
        [Tooltip("Градусов на пиксель движения мыши")] public float mouseSensitivity = 0.1f;
        [Tooltip("Градусов в секунду при полностью отклонённом правом стике")] public float gamepadLookSpeed = 150f;
        public bool invertY;
        [Tooltip("Поле зрения по вертикали, градусы (60 — привычное для игр от первого лица)")] public float fieldOfView = 60f;
        [Tooltip("На сколько градусов шире поле зрения на бегу")] public float sprintFovBoost = 6f;
        [Tooltip("Лёгкое покачивание головы при ходьбе")] public bool headBob = true;

        [Header("Ходьба")]
        public float walkSpeed = 3.2f;
        public float sprintSpeed = 6f;
        public float crouchSpeed = 1.6f;
        [Tooltip("Как быстро набирается и гасится скорость (больше — резче)")] public float acceleration = 12f;
        [Tooltip("Насколько можно рулить в прыжке (0 — никак, 1 — как на земле)")] [Range(0, 1)] public float airControl = 0.35f;

        [Header("Прыжок")]
        [Tooltip("Высота прыжка, м")] public float jumpHeight = 1.0f;
        public float gravity = -22f;
        [Tooltip("Ещё можно прыгнуть, если только что сошёл с края, с")] public float coyoteTime = 0.12f;
        [Tooltip("Нажатие прыжка чуть раньше приземления не теряется, с")] public float jumpBuffer = 0.12f;

        [Header("Рост и приседание")]
        [Tooltip("Рост: от земли до макушки, м")] public float standHeight = 1.8f;
        [Tooltip("Высота присевшего, м")] public float crouchHeight = 1.1f;
        [Tooltip("Глаза стоя, м от земли (у человека ростом 1.8 м — около 1.68)")] public float standEyeHeight = 1.68f;
        [Tooltip("Глаза присев, м от земли")] public float crouchEyeHeight = 1.0f;
        [Tooltip("Скорость перехода стоя ↔ присев")] public float crouchSpeedChange = 10f;
        [Tooltip("Нажать — присесть, нажать ещё раз — встать (иначе — держать)")] public bool crouchToggle;

        [Header("Подсказка")]
        [Tooltip("Сколько секунд показывать управление в начале (0 — не показывать)")] public float hintSeconds = 10f;

        /// <summary>Ввод из кода (катсцена, подсказка-обучение, тест): складывается с клавиатурой и геймпадом.</summary>
        [System.NonSerialized] public Vector2 scriptedMove;
        [System.NonSerialized] public bool scriptedSprint, scriptedCrouch, scriptedJump;

        CharacterController cc;
        float yaw, pitch, verticalVel, height, fov, bobPhase, bobAmount, startTime;
        float lastGrounded = -10f, lastJumpPress = -10f;
        Vector3 planarVel;
        bool crouching, sprinting, cursorLocked;

        public bool IsCrouching => crouching;
        public bool IsSprinting => sprinting;
        public bool IsGrounded => cc && cc.isGrounded;
        public Vector3 Velocity => planarVel + Vector3.up * verticalVel;

        void Reset()
        {
            // при добавлении компонента — человек ростом 1.8 м
            var c = GetComponent<CharacterController>();
            if (!c) return;
            c.radius = 0.3f;
            c.skinWidth = 0.04f;
            c.stepOffset = 0.35f;
            c.slopeLimit = 45f;
            cc = c;
            ApplyHeight(standHeight);
        }

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            if (!cam) cam = GetComponentInChildren<Camera>();
            height = standHeight;
            ApplyHeight(height);
            yaw = transform.eulerAngles.y;
            fov = fieldOfView;
            startTime = Time.time;
        }

        void OnEnable() => LockCursor(true);
        void OnDisable() => LockCursor(false);

        void LockCursor(bool on)
        {
            cursorLocked = on;
            Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !on;
        }

        void Update()
        {
            float dt = Time.deltaTime;

            // ---- курсор ----
            if (Pressed(Btn.Escape)) LockCursor(false);
            else if (!cursorLocked && Pressed(Btn.Click)) LockCursor(true);

            // ---- обзор ----
            Vector2 look = LookDelta(dt);
            yaw += look.x;
            pitch = Mathf.Clamp(pitch + (invertY ? look.y : -look.y), -85f, 85f);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            // ---- приседание: встаём, только если над головой есть место ----
            bool want = crouchToggle ? (Pressed(Btn.Crouch) ? !crouching : crouching) : Held(Btn.Crouch) || scriptedCrouch;
            if (!want && crouching && !CanStand()) want = true;
            crouching = want;
            float targetH = crouching ? crouchHeight : standHeight;
            float newH = Mathf.Lerp(height, targetH, 1f - Mathf.Exp(-crouchSpeedChange * dt));
            if (Mathf.Abs(newH - targetH) < 0.002f) newH = targetH;
            if (!Mathf.Approximately(newH, height)) { height = newH; ApplyHeight(height); }

            // ---- ходьба и бег ----
            bool grounded = cc.isGrounded;
            if (grounded) lastGrounded = Time.time;
            Vector2 move = MoveInput();
            sprinting = (Held(Btn.Sprint) || scriptedSprint) && !crouching && move.y > 0.1f;
            float speed = crouching ? crouchSpeed : sprinting ? sprintSpeed : walkSpeed;
            Vector3 wish = (transform.right * move.x + transform.forward * move.y) * speed;
            float k = acceleration * (grounded ? 1f : airControl);
            planarVel = Vector3.Lerp(planarVel, wish, 1f - Mathf.Exp(-k * dt));

            // ---- прыжок и тяжесть ----
            if (Pressed(Btn.Jump) || scriptedJump) lastJumpPress = Time.time;
            scriptedJump = false;
            if (grounded && verticalVel < 0f) verticalVel = -2f;          // прижимает к земле на спусках
            if (Time.time - lastJumpPress <= jumpBuffer && Time.time - lastGrounded <= coyoteTime && (!crouching || CanStand()))
            {
                verticalVel = Mathf.Sqrt(2f * jumpHeight * -gravity);
                lastJumpPress = lastGrounded = -10f;
                if (crouching && !crouchToggle) crouching = false;
            }
            verticalVel += gravity * dt;
            var flags = cc.Move((planarVel + Vector3.up * verticalVel) * dt);
            if ((flags & CollisionFlags.Above) != 0 && verticalVel > 0f) verticalVel = 0f;   // ударился головой

            // ---- камера: высота глаз, покачивание, поле зрения ----
            if (!cam) return;
            float t = Mathf.InverseLerp(crouchHeight, standHeight, height);
            float eye = Mathf.Lerp(crouchEyeHeight, standEyeHeight, t);
            float planar = new Vector2(planarVel.x, planarVel.z).magnitude;
            bool walking = grounded && planar > 0.3f;
            bobAmount = Mathf.Lerp(bobAmount, headBob && walking ? Mathf.Clamp01(planar / sprintSpeed) : 0f, 1f - Mathf.Exp(-8f * dt));
            if (walking) bobPhase += dt * (5f + planar * 1.3f);
            Vector3 bob = new Vector3(Mathf.Cos(bobPhase * 0.5f) * 0.035f, Mathf.Sin(bobPhase) * 0.045f, 0f) * bobAmount;
            cam.transform.localPosition = new Vector3(0f, eye, 0f) + bob;
            cam.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            fov = Mathf.Lerp(fov, fieldOfView + (sprinting && planar > walkSpeed ? sprintFovBoost : 0f), 1f - Mathf.Exp(-6f * dt));
            cam.fieldOfView = fov;
        }

        // Рост h — от земли до макушки. CharacterController держит капсулу на skinWidth над землёй,
        // поэтому капсула на skinWidth короче и на столько же поднята: ноги на земле, макушка ровно на h.
        void ApplyHeight(float h)
        {
            float skin = cc.skinWidth;
            cc.height = Mathf.Max(cc.radius * 2f + 0.01f, h - skin);
            cc.center = new Vector3(0f, skin + cc.height * 0.5f, 0f);
        }

        bool CanStand()
        {
            float r = cc.radius * 0.95f;
            Vector3 bottom = transform.position + Vector3.up * (cc.radius + 0.05f);
            Vector3 top = transform.position + Vector3.up * (standHeight - cc.radius);
            cc.enabled = false;                                // чтобы не задеть самого себя
            bool blocked = Physics.CheckCapsule(bottom, top, r, ~0, QueryTriggerInteraction.Ignore);
            cc.enabled = true;
            return !blocked;
        }

        /// <summary>Переставить игрока (без рывков скорости).</summary>
        public void Teleport(Vector3 position, float yawDegrees)
        {
            cc.enabled = false;
            transform.position = position;
            cc.enabled = true;
            yaw = yawDegrees;
            pitch = 0f;
            planarVel = Vector3.zero;
            verticalVel = 0f;
        }

        void OnGUI()
        {
            if (hintSeconds <= 0f) return;
            float age = Time.time - startTime;
            if (age > hintSeconds && cursorLocked) return;
            float a = cursorLocked ? Mathf.Clamp01(hintSeconds - age) : 1f;
            var c = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, a);
            const string text = "WASD — ходить   Shift — бег   Пробел — прыжок   C / Ctrl — присесть   Esc — курсор";
            var style = new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.MiddleCenter };
            var r = new Rect(0, Screen.height - 48, Screen.width, 30);
            GUI.color = new Color(0f, 0f, 0f, a * 0.5f);
            GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), cursorLocked ? text : "Щёлкните по окну игры, чтобы смотреть мышью", style);
            GUI.color = new Color(1f, 1f, 1f, a);
            GUI.Label(r, cursorLocked ? text : "Щёлкните по окну игры, чтобы смотреть мышью", style);
            GUI.color = c;
        }

        // ---------- ввод ----------
        enum Btn { Jump, Sprint, Crouch, Escape, Click }

        Vector2 MoveInput()
        {
            Vector2 v = Vector2.zero;
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v.y += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v.y -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) v.x += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) v.x -= 1f;
            }
            var gp = Gamepad.current;
            if (gp != null) v += gp.leftStick.ReadValue();
#else
            v = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
#endif
            return Vector2.ClampMagnitude(v + scriptedMove, 1f);
        }

        Vector2 LookDelta(float dt)
        {
            Vector2 d = Vector2.zero;
#if ENABLE_INPUT_SYSTEM
            var m = Mouse.current;
            if (m != null && cursorLocked) d += m.delta.ReadValue() * mouseSensitivity;
            var gp = Gamepad.current;
            if (gp != null) d += gp.rightStick.ReadValue() * gamepadLookSpeed * dt;
#else
            if (cursorLocked) d += new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * (mouseSensitivity * 20f);
#endif
            return d;
        }

        bool Held(Btn b)
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            var gp = Gamepad.current;
            switch (b)
            {
                case Btn.Sprint: return (kb != null && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed)) || (gp != null && gp.leftStickButton.isPressed);
                case Btn.Crouch: return (kb != null && (kb.cKey.isPressed || kb.leftCtrlKey.isPressed)) || (gp != null && gp.buttonEast.isPressed);
                case Btn.Jump: return (kb != null && kb.spaceKey.isPressed) || (gp != null && gp.buttonSouth.isPressed);
            }
            return false;
#else
            switch (b)
            {
                case Btn.Sprint: return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                case Btn.Crouch: return Input.GetKey(KeyCode.C) || Input.GetKey(KeyCode.LeftControl);
                case Btn.Jump: return Input.GetKey(KeyCode.Space);
            }
            return false;
#endif
        }

        bool Pressed(Btn b)
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            var gp = Gamepad.current;
            switch (b)
            {
                case Btn.Jump: return (kb != null && kb.spaceKey.wasPressedThisFrame) || (gp != null && gp.buttonSouth.wasPressedThisFrame);
                case Btn.Crouch: return (kb != null && (kb.cKey.wasPressedThisFrame || kb.leftCtrlKey.wasPressedThisFrame)) || (gp != null && gp.buttonEast.wasPressedThisFrame);
                case Btn.Escape: return (kb != null && kb.escapeKey.wasPressedThisFrame) || (gp != null && gp.startButton.wasPressedThisFrame);
                case Btn.Click: return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
            }
            return false;
#else
            switch (b)
            {
                case Btn.Jump: return Input.GetKeyDown(KeyCode.Space);
                case Btn.Crouch: return Input.GetKeyDown(KeyCode.C) || Input.GetKeyDown(KeyCode.LeftControl);
                case Btn.Escape: return Input.GetKeyDown(KeyCode.Escape);
                case Btn.Click: return Input.GetMouseButtonDown(0);
            }
            return false;
#endif
        }
    }
}
