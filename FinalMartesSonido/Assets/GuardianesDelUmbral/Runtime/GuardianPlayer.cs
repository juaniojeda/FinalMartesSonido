using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
#endif

namespace GuardianesDelUmbral
{
    [RequireComponent(typeof(CharacterController))]
    [DefaultExecutionOrder(-100)]
    public sealed class GuardianPlayer : MonoBehaviour
    {
        public Camera viewCamera;
        public Transform spawnPoint;
        public float walkSpeed = 4f;
        public float sprintSpeed = 6f;
        public float mouseSensitivity = 0.085f;
        public float gravity = 22f;
        public float jumpHeight = 1.25f;
        [Range(0f, .25f)] public float coyoteTime = .12f;
        [Range(0f, .25f)] public float jumpBufferTime = .12f;
        public bool CanControl { get; set; } = true;
        public bool PointerLocked { get; private set; }
        internal int PointerLockFrame { get; private set; } = -1;
        public bool SoundMenuOpen { get; private set; }
        readonly GuardianSoundMenu soundMenu = new GuardianSoundMenu();
        GameObject SoundMenuEmitter => viewCamera ? viewCamera.gameObject : gameObject;
        float previousTimeScale;
        bool restoreLock;
        public bool IsGrounded => controller && controller.enabled && controller.isGrounded;
        public int JumpSerial { get; private set; }
        public float VerticalSpeed => verticalSpeed;

        CharacterController controller;
        GuardianFootsteps footsteps;
        Vector3 initialPosition;
        Quaternion initialRotation;
        float verticalSpeed;
        float pitch;
        float zoom, normalFov;
        bool shaking;
        Quaternion steadyRotation;
        float lastGroundedTime = -100f;
        float lastJumpPressedTime = -100f;

        void Awake()
        {
            controller = GetComponent<CharacterController>();
            footsteps = GetComponent<GuardianFootsteps>();
            if (!viewCamera) viewCamera = GetComponentInChildren<Camera>();
            initialPosition = transform.position;
            initialRotation = transform.rotation;
        }

        void Start() => SetPointerLock(true);

        void OnDestroy() => soundMenu.Dispose();

        void OnDisable()
        {
            ClearReleaseFeedback();
            if (SoundMenuOpen) CloseSoundMenu();
            if (footsteps) footsteps.ResetMovement();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            PointerLocked = false;
        }

        public void SetPointerLock(bool locked)
        {
            if (SoundMenuOpen) { restoreLock = locked; locked = false; }
            if (locked && !PointerLocked) PointerLockFrame = Time.frameCount;
            PointerLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            if (!locked && !SoundMenuOpen) GuardianUiTheme.SetCursor(false);
            Cursor.visible = !locked;
        }

        void OpenSoundMenu()
        {
            restoreLock = PointerLocked;
            previousTimeScale = Time.timeScale;
            SetPointerLock(false);
            SoundMenuOpen = true;
            // Keep the sound engine running so volume changes can be heard immediately.
            Time.timeScale = 0f;
            if (footsteps) footsteps.ResetMovement();
        }

        internal void CloseSoundMenu()
        {
            soundMenu.Hide();
            SoundMenuOpen = false;
            Time.timeScale = previousTimeScale;
            ForestLobbySettings.Save();
            SetPointerLock(restoreLock);
        }

        void ResumeGame()
        {
            soundMenu.PlayResumeSound(SoundMenuEmitter);
            CloseSoundMenu();
        }

        void OnGUI()
        {
#if UNITY_EDITOR
            // The Game view can consume Escape to release its cursor before the Input System sees it.
            var e = Event.current;
            if (e.rawType == EventType.KeyDown && e.keyCode == KeyCode.Escape)
                HandleEditorEscape();
#endif
            if (SoundMenuOpen) soundMenu.Draw();
        }

#if UNITY_EDITOR
        float lastEscape = -1f;
        bool hadCursorLock;

        void HandleEditorEscape()
        {
            // IMGUI, the keyboard and the cursor release may all report the same press.
            if (Time.realtimeSinceStartup - lastEscape < .15f) return;
            lastEscape = Time.realtimeSinceStartup;
            hadCursorLock = false;
            if (SoundMenuOpen) ResumeGame();
            else OpenSoundMenu();
        }
#endif

        public void ResetToSpawn()
        {
            RespawnAt(spawnPoint ? spawnPoint.position : initialPosition,
                spawnPoint ? spawnPoint.rotation : initialRotation);
        }

        public void RespawnAt(Vector3 position, Quaternion rotation)
        {
            ClearReleaseFeedback();
            if (footsteps) footsteps.ResetMovement();
            if (!controller) controller = GetComponent<CharacterController>();
            bool wasEnabled = controller.enabled;
            controller.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            controller.enabled = wasEnabled;
            verticalSpeed = 0f;
            pitch = 0f;
            lastGroundedTime = lastJumpPressedTime = -100f;
            if (viewCamera) viewCamera.transform.localRotation = Quaternion.identity;
        }

        /// <summary>Frames a story beat without fighting the next mouse update.</summary>
        public void LookAt(Vector3 worldPoint)
        {
            if (!viewCamera) return;
            Vector3 direction = worldPoint - viewCamera.transform.position;
            if (direction.sqrMagnitude < .0001f) return;
            float flat = new Vector2(direction.x, direction.z).magnitude;
            float yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            pitch = Mathf.Clamp(-Mathf.Atan2(direction.y, flat) * Mathf.Rad2Deg, -82f, 82f);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            viewCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        public void Teleport(Transform point)
        { if (point) RespawnAt(point.position, point.rotation); }

        // Applied after input and interaction tests. Never add the vibration to the player's aim.
        internal void ApplyReleaseFeedback(float hold, float opening, float rise)
        {
            if (!viewCamera) return;
            if (hold > 0f || zoom > 0f)
            {
                if (zoom == 0f) normalFov = viewCamera.fieldOfView;
                zoom = Mathf.MoveTowards(zoom, hold * (2f - hold), Time.deltaTime * 4f);
                viewCamera.fieldOfView = normalFov * (1f - .1f * zoom);
            }

            // Sample the actual lift. Ease in as the supports start moving and settle
            // with a short impact just before they lock into place.
            float strength = 0f;
            if (rise > 0f && rise < 1f)
            {
                float rumble = Mathf.SmoothStep(0f, .82f, rise / .16f) * Mathf.SmoothStep(1f, 0f, (rise - .65f) / .35f);
                float impact = Mathf.Max(0f, 1f - Mathf.Abs(rise - .94f) / .06f);
                strength = rumble + impact;
            }
            else if (opening > 0f && opening < 1f) strength = Mathf.Sqrt(4f * opening * (1f - opening));
            if (strength <= 0f) return;
            float t = Time.time * 17f;
            float vertical = Mathf.PerlinNoise(t, 1.7f) - .5f;
            float lateral = Mathf.PerlinNoise(t, 7.3f) - .5f;
            steadyRotation = viewCamera.transform.localRotation;
            shaking = true;
            viewCamera.transform.localRotation = steadyRotation *
                Quaternion.Euler(new Vector3(vertical * 1.85f, lateral * 1.35f, lateral * .4f) * strength);
        }

        void ClearShake()
        {
            if (shaking && viewCamera) viewCamera.transform.localRotation = steadyRotation;
            shaking = false;
        }

        internal void ClearReleaseFeedback()
        {
            ClearShake();
            if (zoom > 0f && viewCamera) viewCamera.fieldOfView = normalFov;
            zoom = 0f;
        }

        void Update()
        {
            ClearShake();
            if (transform.position.y < -20f) ResetToSpawn();
            // Cursor control remains available while a manually paced story locks movement.

            Vector2 move = Vector2.zero;
            Vector2 look = Vector2.zero;
            bool sprint = false, jump = false, escape = false, click = false;
#if ENABLE_INPUT_SYSTEM
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (keyboard != null)
            {
                move.x = MovementAxis(keyboard.dKey, keyboard.rightArrowKey, keyboard.aKey, keyboard.leftArrowKey);
                move.y = MovementAxis(keyboard.wKey, keyboard.upArrowKey, keyboard.sKey, keyboard.downArrowKey);
                sprint = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
                jump = keyboard.spaceKey.wasPressedThisFrame;
                escape = keyboard.escapeKey.wasPressedThisFrame;
            }
            if (mouse != null)
            {
                look = mouse.delta.ReadValue() * mouseSensitivity;
                click = mouse.leftButton.wasPressedThisFrame;
            }
#else
            move = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            look = new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * 1.8f;
            sprint = Input.GetKey(KeyCode.LeftShift);
            jump = Input.GetKeyDown(KeyCode.Space);
            escape = Input.GetKeyDown(KeyCode.Escape);
            click = Input.GetMouseButtonDown(0);
#endif
#if UNITY_EDITOR
            bool captured = PointerLocked && Cursor.lockState == CursorLockMode.Locked;
            bool releasedInGame = hadCursorLock && PointerLocked && !captured && Application.isFocused;
            hadCursorLock = captured;
            if (escape || releasedInGame)
            {
                HandleEditorEscape();
                return;
            }
#else
            if (escape)
            {
                if (SoundMenuOpen) ResumeGame();
                else OpenSoundMenu();
                return;
            }
#endif
            if (SoundMenuOpen)
            {
                if (soundMenu.HandleInput(SoundMenuEmitter)) ResumeGame();
                return;
            }
            // Unity also releases the pointer when the editor loses focus.
            if (Cursor.lockState != CursorLockMode.Locked) PointerLocked = false;
            if (!PointerLocked && click && CanControl) SetPointerLock(true);
            if (!CanControl || !PointerLocked)
            {
                if (footsteps) footsteps.ResetMovement();
                return;
            }

            if (viewCamera)
            {
                look *= ForestLobbySettings.MouseSensitivity;
                if (ForestLobbySettings.InvertMouseY) look.y = -look.y;
                pitch = Mathf.Clamp(pitch - look.y, -82f, 82f);
                viewCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                transform.Rotate(Vector3.up, look.x, Space.World);
            }
            Move(Vector2.ClampMagnitude(move, 1f), sprint, jump);
        }

#if ENABLE_INPUT_SYSTEM
        static float MovementAxis(KeyControl positive, KeyControl alternatePositive,
            KeyControl negative, KeyControl alternateNegative)
        {
            // Read both bindings so the Input System tracks quick presses on either key.
            bool positivePressed = MovementKeyPressed(positive) | MovementKeyPressed(alternatePositive);
            bool negativePressed = MovementKeyPressed(negative) | MovementKeyPressed(alternateNegative);
            return (positivePressed ? 1f : 0f) - (negativePressed ? 1f : 0f);
        }

        static bool MovementKeyPressed(KeyControl key) => key.wasPressedThisFrame || key.isPressed;
#endif

        void Move(Vector2 move, bool sprint, bool jump)
        {
            bool playMovementAudio = footsteps && footsteps.isActiveAndEnabled;
            Vector3 velocity = (transform.right * move.x + transform.forward * move.y)
                * (sprint ? sprintSpeed : walkSpeed);
            if (controller.isGrounded && verticalSpeed <= 0f)
            { lastGroundedTime = Time.time; verticalSpeed = -3f; }
            if (jump) lastJumpPressedTime = Time.time;
            if (Time.time - lastGroundedTime <= coyoteTime && Time.time - lastJumpPressedTime <= jumpBufferTime)
            {
                verticalSpeed = Mathf.Sqrt(2f * gravity * jumpHeight);
                lastGroundedTime = lastJumpPressedTime = -100f;
                JumpSerial++;
                if (playMovementAudio) footsteps.PlayJump();
            }
            verticalSpeed -= gravity * Time.deltaTime;
            velocity.y = verticalSpeed;
            Vector3 previousPosition = transform.position;
            CollisionFlags collisions = controller.Move(velocity * Time.deltaTime);
            if (playMovementAudio)
                footsteps.RecordMovement(transform.position - previousPosition,
                    (collisions & CollisionFlags.Below) != 0, move.sqrMagnitude > 0f, sprint);
        }
    }
}
