using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Movimentacao isolada do jogador para a cena NpcLlmNavMesh, baseada em PlayerFreeMovement
/// com CharacterController para colidir com paredes e suporte a bloqueio durante o chat.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public sealed class NpcPlayerMovement : MonoBehaviour
{
    [SerializeField] private float speed = 5f;
    [SerializeField] private float gravity = -9.81f;

    private CharacterController controller;
    private float verticalVelocity;
    private bool movementEnabled = true;

    public bool IsMovementEnabled => movementEnabled;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
    }

    public void SetMovementEnabled(bool enabled)
    {
        movementEnabled = enabled;
    }

    private void Update()
    {
        if (controller == null)
            return;

        if (controller.isGrounded && verticalVelocity < 0f)
            verticalVelocity = -2f;

        verticalVelocity += gravity * Time.deltaTime;

        Vector3 horizontalMove = Vector3.zero;
        if (movementEnabled)
        {
            Vector2 input = ReadMoveInput();
            if (input.sqrMagnitude > 0.001f)
            {
                Vector3 direction = new Vector3(input.x, 0f, input.y).normalized;
                horizontalMove = direction * speed;
                transform.forward = direction;
            }
        }

        Vector3 motion = (horizontalMove + Vector3.up * verticalVelocity) * Time.deltaTime;
        controller.Move(motion);
    }

    private static Vector2 ReadMoveInput()
    {
        Vector2 input = Vector2.zero;
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) input.x -= 1f;
            if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) input.x += 1f;
            if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) input.y -= 1f;
            if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) input.y += 1f;
            return input;
        }

        input.x = Input.GetAxisRaw("Horizontal");
        input.y = Input.GetAxisRaw("Vertical");
        return input;
    }
}
