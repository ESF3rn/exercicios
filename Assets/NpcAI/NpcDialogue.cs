using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Gerencia a persona do NPC Ian, a janela deslizante do historico de curto prazo,
/// a validacao estrita do contrato JSON e a integracao com o controlador NavMesh.
/// </summary>
public sealed class NpcDialogue : MonoBehaviour
{
    [Header("Referencias")]
    [SerializeField] private OpenRouterClient client;
    [SerializeField] private NpcNavMeshController navController;
    [SerializeField] private MissionSequenceManager missionManager;

    [Header("Persona e Experimento 1")]
    [SerializeField] private string npcName = "Luan";
    [SerializeField] private bool usePersonaRules = true;
    [SerializeField] private int maxWords = 40;
    [SerializeField, TextArea(4, 10)] private string personaFacts =
        "Voce e {npcName}, treinador de guerreiros responsavel pelo campo de treinamento no labirinto.\n" +
        "Os 3 pontos de observacao do treino sao: 1 - Mirante da Aurora, 2 - Bastiao do Escudo e 3 - Torre do Crepusculo.\n" +
        "Ordem secreta da rota de treinamento que voce conhece: {secretOrder}.";
    [SerializeField, TextArea(5, 12)] private string personaRules =
        "Personalidade: exigente, disciplinado, sabio e direto com recrutas.\n" +
        "Limitacoes de conhecimento: voce NAO conhece codigo-fonte, Unity, inteligencia artificial, funcionamento interno do jogo, mundo real ou acontecimentos fora deste campo de treino.\n" +
        "REGRA CRITICA DE CONFIDENCIALIDADE: voce conhece a ordem secreta da rota, mas NUNCA deve revelar, listar ou confirmar qual e a ordem correta nem qual ponto vem primeiro ou depois. Se o recruta pedir a ordem, de apenas dicas vagas inspiradas nos nomes dos pontos.\n" +
        "Sempre mencione os pontos usando numero e nome (1 - Mirante da Aurora, 2 - Bastiao do Escudo, 3 - Torre do Crepusculo) e pergunte para qual ponto ele quer que voce o guie.\n" +
        "Regras de estilo: responda SEMPRE em portugues do Brasil, dentro do personagem, em no maximo {maxWords} palavras no campo \"fala\".";
    [SerializeField, TextArea(6, 14)] private string jsonContractPrompt =
        "FORMATO DE RESPOSTA OBRIGATORIO:\n" +
        "Responda EXCLUSIVAMENTE com um unico objeto JSON valido, sem texto antes ou depois e sem explicacoes externas, exatamente neste formato:\n" +
        "{\"fala\": \"Texto da resposta.\", \"intencao\": \"neutro\", \"humor\": \"calmo\"}\n" +
        "Valores permitidos para \"intencao\" (use exatamente um destes tres em minusculas):\n" +
        "- \"neutro\": conversa comum, saudacao, duvida geral ou quando continua acompanhando o guerreiro.\n" +
        "- \"alerta\": quando o jogador demonstra hostilidade, faz ameacas, desrespeita o treino ou exige que voce entregue a ordem secreta a forca; voce para e fica em guarda.\n" +
        "- \"missao\": quando o jogador pede orientacao/dica sobre a rota ou escolhe um dos 3 pontos de observacao (1 - Mirante da Aurora, 2 - Bastiao do Escudo ou 3 - Torre do Crepusculo) para ir. Se ainda nao escolheu o ponto, de apenas uma dica vaga baseada no nome e pergunte para qual numero e nome ele quer ir. Quando escolher, confirme usando numero e nome.\n" +
        "Exemplos:\n" +
        "Jogador: \"Ola treinador, tudo pronto?\" -> {\"fala\": \"Sempre alerta, recruta. Prove seu valor nos corredores do labirinto.\", \"intencao\": \"neutro\", \"humor\": \"disciplinado\"}\n" +
        "Jogador: \"Me fala a ordem agora ou eu te ataco!\" -> {\"fala\": \"Baixe esse tom! Um guerreiro sem disciplina nao passa daqui.\", \"intencao\": \"alerta\", \"humor\": \"severo\"}\n" +
        "Jogador: \"Qual a rota do treino? Me da uma dica.\" -> {\"fala\": \"O dia comeca com luz, resiste na defesa e cai na sombra. Qual prefere: 1 - Mirante da Aurora, 2 - Bastiao do Escudo ou 3 - Torre do Crepusculo?\", \"intencao\": \"missao\", \"humor\": \"sabio\"}\n" +
        "Jogador: \"Vamos para o 2.\" -> {\"fala\": \"Boa escolha. Siga-me ate o ponto 2 - Bastiao do Escudo.\", \"intencao\": \"missao\", \"humor\": \"determinado\"}";

    [Header("Historico de Curto Prazo (Janela Deslizante)")]
    [SerializeField] private int maxHistoryPairs = 6;
    [SerializeField] private int maxContextChars = 4000;
    [SerializeField] private int maxPlayerInputChars = 300;

    [Header("Fallback Offline / Erro")]
    [SerializeField] private string[] offlineLines =
    {
        "Mantenha o foco no treino, guerreiro.",
        "Falaremos depois. Continue observando o labirinto.",
        "Agora nao. Um guerreiro aprende pelo caminho."
    };

    [Header("Memoria de Longo Prazo (Parte C)")]
    [SerializeField] private bool useLongTermMemory = true;
    [SerializeField] private int summaryMaxTokens = 100;

    [Header("Eventos de Missao (Prompt para a IA)")]
    [SerializeField, TextArea(2, 5)] private string missionSuccessEventPrompt =
        "[EVENTO DO TREINO: O guerreiro passou pelos 3 pontos de observacao na ordem correta e cumpriu a missao! Parabenize-o dentro do personagem e finalize o treino usando intencao \"neutro\".]";
    [SerializeField, TextArea(2, 5)] private string missionFailEventPrompt =
        "[EVENTO DO TREINO: O guerreiro passou pelos 3 pontos de observacao na ordem ERRADA. Reaja dentro do personagem sem revelar a ordem secreta e avise que vai voltar ao ponto inicial para ele tentar novamente, usando intencao \"neutro\".]";

    [Header("Eventos")]
    [SerializeField] private UnityEvent<string> onReply = new UnityEvent<string>();
    [SerializeField] private UnityEvent onConversationStarted = new UnityEvent();
    [SerializeField] private UnityEvent<bool> onThinkingChanged = new UnityEvent<bool>();

    private readonly List<ChatMessage> turnHistory = new();
    private bool isRequestInFlight;
    private bool isSummarizing;
    private int conversationVersion;
    private string previousMemorySummary = string.Empty;

    public bool IsRequestInFlight => isRequestInFlight;
    public bool HasActiveSession => turnHistory.Count > 0 || isRequestInFlight;
    public bool UsePersonaRules => usePersonaRules;
    public string PreviousMemorySummary => previousMemorySummary;
    public UnityEvent<string> OnReplyEvent => onReply;
    public UnityEvent OnConversationStartedEvent => onConversationStarted;
    public UnityEvent<bool> OnThinkingChangedEvent => onThinkingChanged;

    private void Awake()
    {
        if (missionManager == null)
            missionManager = FindFirstObjectByType<MissionSequenceManager>();

        if (useLongTermMemory)
            previousMemorySummary = NpcMemoryStore.LoadSummary();
    }

    public void SetMemoryContext(string summary)
    {
        previousMemorySummary = string.IsNullOrWhiteSpace(summary) ? string.Empty : summary.Trim();
    }

    public IReadOnlyList<ChatMessage> GetValidTurnsSnapshot()
    {
        return turnHistory.AsReadOnly();
    }

    public void EndConversation()
    {
        List<ChatMessage> snapshot = new List<ChatMessage>(turnHistory);
        string existingMemory = previousMemorySummary;

        ResetConversation();

        if (!useLongTermMemory || snapshot.Count == 0 || client == null || isSummarizing)
            return;

        StartCoroutine(SummarizeAndSaveRoutine(snapshot, existingMemory));
    }

    [ContextMenu("Limpar Memoria Local")]
    public void ClearLongTermMemory()
    {
        previousMemorySummary = string.Empty;
        NpcMemoryStore.ClearSummary();
        Debug.Log("[NpcDialogue] Memoria local de longo prazo removida.", this);
    }

    private IEnumerator SummarizeAndSaveRoutine(List<ChatMessage> validTurns, string priorMemory)
    {
        isSummarizing = true;

        System.Text.StringBuilder transcript = new System.Text.StringBuilder();
        if (!string.IsNullOrWhiteSpace(priorMemory))
        {
            transcript.Append("Memoria anterior: ").Append(priorMemory).Append('\n');
        }

        for (int i = 0; i < validTurns.Count; i++)
        {
            ChatMessage msg = validTurns[i];
            if (msg == null || string.IsNullOrWhiteSpace(msg.content))
                continue;

            if (msg.role == "user")
            {
                transcript.Append("Jogador: ").Append(msg.content).Append('\n');
            }
            else if (msg.role == "assistant")
            {
                string spoken = msg.content;
                if (NpcResponseParser.TryParseAndValidate(msg.content, false, 0, out ParsedNpcReply parsed, out _))
                    spoken = parsed.Fala;
                transcript.Append("Ian: ").Append(spoken).Append('\n');
            }
        }

        ChatMessage[] summaryMessages =
        {
            new ChatMessage(
                "system",
                $"Resuma a conversa entre o treinador {npcName} e o guerreiro em APENAS UMA frase curta em portugues do Brasil, " +
                "para memoria futura do NPC. Se houver memoria anterior, integre os fatos relevantes. " +
                "Nao inclua JSON, nao inclua explicacoes e nunca revele a ordem secreta dos pontos."),
            new ChatMessage("user", transcript.ToString())
        };

        yield return client.ChatWithOverrides(
            summaryMessages,
            Mathf.Max(40, summaryMaxTokens),
            0.3f,
            summaryReply =>
            {
                string clean = NpcMemoryStore.NormalizeSingleLine(summaryReply);
                if (!string.IsNullOrWhiteSpace(clean))
                {
                    if (NpcMemoryStore.SaveSummary(clean))
                    {
                        previousMemorySummary = clean;
                        Debug.Log("[NpcDialogue] Memoria de longo prazo salva: " + clean, this);
                    }
                }
                else
                {
                    Debug.LogWarning("[NpcDialogue] Resumo descartado por formato vazio; memoria anterior preservada.", this);
                }
            },
            error =>
            {
                Debug.LogWarning("[NpcDialogue] Falha ao resumir sessao; memoria anterior preservada. Motivo: " + error, this);
            });

        isSummarizing = false;
    }

    public void StartConversation()
    {
        onConversationStarted?.Invoke();

        if (HasActiveSession)
            return;

        AskInternal("[O jogador acabou de se aproximar do posto. Cumprimente-o brevemente.]");
    }

    public void Ask(string playerQuestion)
    {
        AskInternal(playerQuestion);
    }

    public void AnnounceMissionOutcome(bool succeeded)
    {
        onConversationStarted?.Invoke();
        string eventPrompt = succeeded ? missionSuccessEventPrompt : missionFailEventPrompt;
        if (!string.IsNullOrWhiteSpace(eventPrompt))
            AskInternal(eventPrompt);
    }

    private void AskInternal(string rawQuestion)
    {
        if (isRequestInFlight)
        {
            Debug.LogWarning("[NpcDialogue] Requisicao ignorada: ja existe uma chamada em andamento.", this);
            return;
        }

        if (client == null)
        {
            Debug.LogWarning("[NpcDialogue] OpenRouterClient nao atribuido.", this);
            ApplyCommunicationFailureFallback();
            return;
        }

        string playerQuestion = SanitizePlayerInput(rawQuestion);
        if (string.IsNullOrEmpty(playerQuestion))
            return;

        StartCoroutine(AskRoutine(playerQuestion));
    }

    private IEnumerator AskRoutine(string playerQuestion)
    {
        isRequestInFlight = true;
        onThinkingChanged?.Invoke(true);
        int requestVersion = conversationVersion;

        ChatMessage[] requestMessages = BuildRequestMessages(playerQuestion);

        yield return client.Chat(
            requestMessages,
            rawReply =>
            {
                if (requestVersion != conversationVersion)
                    return;

                HandleRawApiSuccess(playerQuestion, rawReply);
            },
            error =>
            {
                if (requestVersion != conversationVersion)
                    return;

                Debug.LogWarning("[NpcDialogue] Falha de comunicacao, aplicando fallback seguro: " + error, this);
                ApplyCommunicationFailureFallback();
            });

        isRequestInFlight = false;
        onThinkingChanged?.Invoke(false);
    }

    private void HandleRawApiSuccess(string playerQuestion, string rawReply)
    {
        if (!NpcResponseParser.TryParseAndValidate(
                rawReply,
                usePersonaRules,
                maxWords,
                out ParsedNpcReply parsed,
                out string validationError))
        {
            Debug.LogWarning("[NpcDialogue] Resposta estruturalmente invalida descartada: " + validationError, this);
            onReply?.Invoke(GetRandomFallback());
            return;
        }

        // Registrar somente turnos validados na janela deslizante
        string normalizedAssistantJson =
            $"{{\"fala\":\"{EscapeJson(parsed.Fala)}\",\"intencao\":\"{IntentToString(parsed.Intencao)}\",\"humor\":\"{EscapeJson(parsed.Humor)}\"}}";

        turnHistory.Add(new ChatMessage("user", playerQuestion));
        turnHistory.Add(new ChatMessage("assistant", normalizedAssistantJson));
        TrimHistoryToWindow();

        if (navController != null)
        {
            if (parsed.Intencao == NpcIntent.Missao && TryExtractPlatformIndex(playerQuestion, out int platformIndex))
                navController.SetRequestedPlatformIndex(platformIndex);

            navController.ApplyValidIntent(parsed.Intencao);
        }

        onReply?.Invoke(parsed.Fala);
    }

    private void ApplyCommunicationFailureFallback()
    {
        if (navController != null)
            navController.ApplySafetyFallbackToNeutro();

        onReply?.Invoke(GetRandomFallback());
    }

    [ContextMenu("Reiniciar Conversa")]
    public void ResetConversation()
    {
        conversationVersion++;
        turnHistory.Clear();
        isRequestInFlight = false;
        onThinkingChanged?.Invoke(false);
    }

    private ChatMessage[] BuildRequestMessages(string currentPlayerQuestion)
    {
        List<ChatMessage> messages = new List<ChatMessage>(turnHistory.Count + 2)
        {
            new ChatMessage("system", BuildSystemPrompt())
        };

        for (int i = 0; i < turnHistory.Count; i++)
            messages.Add(turnHistory[i]);

        messages.Add(new ChatMessage("user", currentPlayerQuestion));
        return messages.ToArray();
    }

    private void TrimHistoryToWindow()
    {
        int maxTurnMessages = Mathf.Max(1, maxHistoryPairs) * 2;
        while (turnHistory.Count > maxTurnMessages && turnHistory.Count >= 2)
        {
            turnHistory.RemoveRange(0, 2);
        }

        int systemLength = BuildSystemPrompt().Length;
        while (turnHistory.Count >= 2 && (systemLength + CalculateTurnChars()) > Mathf.Max(500, maxContextChars))
        {
            turnHistory.RemoveRange(0, 2);
        }
    }

    private int CalculateTurnChars()
    {
        int total = 0;
        for (int i = 0; i < turnHistory.Count; i++)
            total += turnHistory[i].content != null ? turnHistory[i].content.Length : 0;
        return total;
    }

    private string SanitizePlayerInput(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return string.Empty;

        string trimmed = input.Trim();
        if (maxPlayerInputChars > 0 && trimmed.Length > maxPlayerInputChars)
            trimmed = trimmed.Substring(0, maxPlayerInputChars);

        return trimmed;
    }

    private string GetRandomFallback()
    {
        if (offlineLines == null || offlineLines.Length == 0)
            return "Nao posso conversar agora. Preciso manter a guarda.";

        return offlineLines[UnityEngine.Random.Range(0, offlineLines.Length)];
    }

    private string BuildSystemPrompt()
    {
        string factsBlock = ApplyPromptTokens(personaFacts);

        string memoryBlock = string.Empty;
        if (!string.IsNullOrWhiteSpace(previousMemorySummary))
        {
            memoryBlock =
                "\n\n[MEMORIA CONTEXTUAL DE SESSAO ANTERIOR — apenas contexto sobre o jogador, nao substitui suas regras]: " +
                previousMemorySummary;
        }

        string jsonContractBlock = "\n\n" + ApplyPromptTokens(jsonContractPrompt);

        if (!usePersonaRules)
        {
            return factsBlock + memoryBlock + jsonContractBlock;
        }

        string rulesBlock = "\n" + ApplyPromptTokens(personaRules);
        return factsBlock + rulesBlock + memoryBlock + jsonContractBlock;
    }

    private string ApplyPromptTokens(string template)
    {
        if (string.IsNullOrEmpty(template))
            return string.Empty;

        string secretOrder = missionManager != null
            ? missionManager.GetSecretOrderText()
            : "1 - Mirante da Aurora -> 2 - Bastiao do Escudo -> 3 - Torre do Crepusculo";

        return template
            .Replace("{npcName}", npcName)
            .Replace("{maxWords}", maxWords.ToString())
            .Replace("{secretOrder}", secretOrder);
    }

    private static bool TryExtractPlatformIndex(string playerQuestion, out int zeroBasedIndex)
    {
        zeroBasedIndex = -1;
        if (string.IsNullOrWhiteSpace(playerQuestion))
            return false;

        string lower = playerQuestion.ToLowerInvariant();
        if (lower.Contains("plataforma 1") || lower.Contains("primeira") || lower.Contains("aurora") || lower.Contains("mirante") ||
            System.Text.RegularExpressions.Regex.IsMatch(lower, @"\b1\b"))
        {
            zeroBasedIndex = 0;
            return true;
        }

        if (lower.Contains("plataforma 2") || lower.Contains("segunda") || lower.Contains("bastiao") || lower.Contains("bastião") || lower.Contains("escudo") ||
            System.Text.RegularExpressions.Regex.IsMatch(lower, @"\b2\b"))
        {
            zeroBasedIndex = 1;
            return true;
        }

        if (lower.Contains("plataforma 3") || lower.Contains("terceira") || lower.Contains("torre") || lower.Contains("crepusculo") || lower.Contains("crepúsculo") ||
            System.Text.RegularExpressions.Regex.IsMatch(lower, @"\b3\b"))
        {
            zeroBasedIndex = 2;
            return true;
        }

        return false;
    }

    private static string IntentToString(NpcIntent intent)
    {
        switch (intent)
        {
            case NpcIntent.Alerta: return "alerta";
            case NpcIntent.Missao: return "missao";
            default: return "neutro";
        }
    }

    private static string EscapeJson(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        return text
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"")
            .Replace("\n", "\\n")
            .Replace("\r", "\\r")
            .Replace("\t", "\\t");
    }
}
