using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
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
        public float jumpHeight = 0.7f;
        public bool CanControl { get; set; } = true;
        public bool PointerLocked { get; private set; }

        CharacterController controller;
        Vector3 initialPosition;
        Quaternion initialRotation;
        float verticalSpeed;
        float pitch;

        void Awake()
        {
            controller = GetComponent<CharacterController>();
            if (!viewCamera) viewCamera = GetComponentInChildren<Camera>();
            initialPosition = transform.position;
            initialRotation = transform.rotation;
        }

        void Start() => SetPointerLock(true);

        void OnDisable()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            PointerLocked = false;
        }

        public void SetPointerLock(bool locked)
        {
            PointerLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        public void ResetToSpawn()
        {
            controller.enabled = false;
            transform.SetPositionAndRotation(spawnPoint ? spawnPoint.position : initialPosition,
                spawnPoint ? spawnPoint.rotation : initialRotation);
            controller.enabled = true;
            verticalSpeed = 0f;
            pitch = 0f;
            if (viewCamera) viewCamera.transform.localRotation = Quaternion.identity;
        }

        void Update()
        {
            if (transform.position.y < -20f) ResetToSpawn();
            if (!CanControl) return;

            Vector2 move = Vector2.zero;
            Vector2 look = Vector2.zero;
            bool sprint = false, jump = false, escape = false, click = false;
#if ENABLE_INPUT_SYSTEM
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (keyboard != null)
            {
                move.x = (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed ? 1f : 0f)
                    - (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed ? 1f : 0f);
                move.y = (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed ? 1f : 0f)
                    - (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed ? 1f : 0f);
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
            // Unity also releases the pointer when the editor loses focus.
            if (Cursor.lockState != CursorLockMode.Locked) PointerLocked = false;
            if (escape) SetPointerLock(!PointerLocked);
            else if (!PointerLocked && click) SetPointerLock(true);
            if (!PointerLocked) return;

            if (viewCamera)
            {
                pitch = Mathf.Clamp(pitch - look.y, -82f, 82f);
                viewCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                transform.Rotate(Vector3.up, look.x, Space.World);
            }
            move = Vector2.ClampMagnitude(move, 1f);
            Vector3 velocity = (transform.right * move.x + transform.forward * move.y)
                * (sprint ? sprintSpeed : walkSpeed);
            if (controller.isGrounded && verticalSpeed < 0f) verticalSpeed = -3f;
            if (controller.isGrounded && jump) verticalSpeed = Mathf.Sqrt(2f * gravity * jumpHeight);
            verticalSpeed -= gravity * Time.deltaTime;
            velocity.y = verticalSpeed;
            controller.Move(velocity * Time.deltaTime);
        }
    }
}
