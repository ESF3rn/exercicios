using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// UI de chat em UI Toolkit conectada ao NpcDialogue e ao NpcNavMeshController.
/// Exibe o indicador visual da intencao atual (mesmo com o chat fechado),
/// feedback de pensamento, bloqueio de envios simultaneos e botao de encerrar.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public sealed class NpcChatUI : MonoBehaviour
{
    [Header("Referencias")]
    [SerializeField] private NpcDialogue dialogue;
    [SerializeField] private NpcNavMeshController navController;
    [SerializeField] private NpcPlayerMovement playerMovement;
    [SerializeField] private string npcDisplayName = "Luan";

    private UIDocument uiDocument;
    private VisualElement root;
    private VisualElement intentBadge;
    private Label intentLabel;
    private VisualElement chatRoot;
    private VisualElement chatLog;
    private ScrollView chatScroll;
    private TextField chatInput;
    private Button sendButton;
    private Button endChatButton;
    private Label thinkingLabel;

    private bool isThinking;

    public bool IsOpen => chatRoot != null && chatRoot.style.display == DisplayStyle.Flex;

    private void Awake()
    {
        uiDocument = GetComponent<UIDocument>();
        root = uiDocument.rootVisualElement;

        intentBadge = root.Q<VisualElement>("intent-badge");
        intentLabel = root.Q<Label>("intent-label");
        chatRoot = root.Q<VisualElement>("chat-root");
        chatLog = root.Q<VisualElement>("chat-log");
        chatScroll = root.Q<ScrollView>("chat-scroll");
        chatInput = root.Q<TextField>("chat-input");
        sendButton = root.Q<Button>("chat-send-button");
        endChatButton = root.Q<Button>("chat-end-button");
        thinkingLabel = root.Q<Label>("thinking-label");

        Label nameLabel = root.Q<Label>("npc-name-label");
        if (nameLabel != null)
            nameLabel.text = npcDisplayName;

        if (sendButton != null)
            sendButton.clicked += OnSendClicked;

        if (endChatButton != null)
            endChatButton.clicked += OnEndChatClicked;

        if (chatInput != null)
            chatInput.RegisterCallback<KeyDownEvent>(OnInputKeyDown);

        SetThinkingState(false);
        CloseChat();
    }

    private void OnEnable()
    {
        if (navController != null)
            navController.OnIntentChanged += UpdateIntentIndicator;

        if (dialogue != null)
            dialogue.OnThinkingChangedEvent.AddListener(SetThinkingState);
    }

    private void Start()
    {
        if (navController != null)
            UpdateIntentIndicator(navController.CurrentIntent);
        else
            UpdateIntentIndicator(NpcIntent.Neutro);
    }

    private void OnDisable()
    {
        if (navController != null)
            navController.OnIntentChanged -= UpdateIntentIndicator;

        if (dialogue != null)
            dialogue.OnThinkingChangedEvent.RemoveListener(SetThinkingState);
    }

    private void OnDestroy()
    {
        if (sendButton != null)
            sendButton.clicked -= OnSendClicked;

        if (endChatButton != null)
            endChatButton.clicked -= OnEndChatClicked;

        if (chatInput != null)
            chatInput.UnregisterCallback<KeyDownEvent>(OnInputKeyDown);
    }

    private void OnInputKeyDown(KeyDownEvent evt)
    {
        if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
        {
            evt.StopPropagation();
            OnSendClicked();
        }
    }

    public void OpenChat()
    {
        if (chatRoot != null)
            chatRoot.style.display = DisplayStyle.Flex;

        if (playerMovement != null)
            playerMovement.SetMovementEnabled(false);

        if (chatInput != null)
            chatInput.schedule.Execute(() => chatInput.Focus());
    }

    public void CloseChat()
    {
        if (chatRoot != null)
            chatRoot.style.display = DisplayStyle.None;

        if (playerMovement != null)
            playerMovement.SetMovementEnabled(true);
    }

    private void OnSendClicked()
    {
        if (isThinking || dialogue == null || dialogue.IsRequestInFlight || chatInput == null)
            return;

        string message = chatInput.value;
        if (string.IsNullOrWhiteSpace(message))
            return;

        AddLine(message.Trim(), isPlayer: true);
        chatInput.value = string.Empty;
        chatInput.Focus();

        dialogue.Ask(message);
    }

    private void OnEndChatClicked()
    {
        CloseChat();
        if (dialogue != null)
            dialogue.EndConversation();
    }

    public void OnNpcReply(string reply)
    {
        if (string.IsNullOrWhiteSpace(reply))
            return;

        AddLine(reply, isPlayer: false);
    }

    public void SetThinkingState(bool thinking)
    {
        isThinking = thinking;

        if (thinkingLabel != null)
            thinkingLabel.style.display = thinking ? DisplayStyle.Flex : DisplayStyle.None;

        if (sendButton != null)
            sendButton.SetEnabled(!thinking);
    }

    public void UpdateIntentIndicator(NpcIntent intent)
    {
        if (intentBadge == null || intentLabel == null)
            return;

        intentBadge.RemoveFromClassList("intent-neutro");
        intentBadge.RemoveFromClassList("intent-alerta");
        intentBadge.RemoveFromClassList("intent-missao");

        switch (intent)
        {
            case NpcIntent.Alerta:
                intentBadge.AddToClassList("intent-alerta");
                intentLabel.text = "Intencao: Alerta";
                break;
            case NpcIntent.Missao:
                intentBadge.AddToClassList("intent-missao");
                intentLabel.text = "Intencao: Missao";
                break;
            default:
                intentBadge.AddToClassList("intent-neutro");
                intentLabel.text = "Intencao: Neutro";
                break;
        }
    }

    private void AddLine(string text, bool isPlayer)
    {
        if (chatLog == null)
            return;

        Label label = new Label((isPlayer ? "Voce: " : npcDisplayName + ": ") + text);
        label.AddToClassList("chat-line");
        label.AddToClassList(isPlayer ? "chat-line-player" : "chat-line-npc");
        chatLog.Add(label);

        if (chatScroll != null)
            chatScroll.schedule.Execute(() => chatScroll.scrollOffset = new Vector2(0f, float.MaxValue));
    }
}
