using System;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

public enum NpcIntent
{
    Neutro,
    Alerta,
    Missao
}

/// <summary>
/// Controlador deterministico de movimentacao do NPC baseado em NavMeshAgent.
/// Interpreta apenas as tres intencoes permitidas (Neutro, Alerta, Missao),
/// sem permitir controle direto de posicoes ou componentes pelo LLM.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public sealed class NpcNavMeshController : MonoBehaviour
{
    [Header("Referencias")]
    [SerializeField] private Transform player;
    [SerializeField] private Transform missionTarget;
    [SerializeField] private Transform[] missionTargets;
    [SerializeField] private MissionSequenceManager missionManager;
    [SerializeField] private NpcDialogue dialogue;
    [SerializeField] private NpcChatUI chatUI;

    [Header("Navegacao (NavMesh)")]
    [SerializeField] private float followDistance = 2.5f;
    [SerializeField] private float destinationUpdateInterval = 0.15f;
    [SerializeField] private float missionArrivalTolerance = 0.7f;
    [SerializeField] private float waypointPauseDuration = 1.5f;
    [SerializeField] private float alertRotationSpeed = 8f;

    [Header("Interacao com o Jogador")]
    [SerializeField] private float talkRadius = 2.3f;
    [SerializeField] private float interactRadius = 3.5f;
    [SerializeField] private float conversationCooldown = 15f;

    [Header("Estado Atual (Somente Leitura)")]
    [SerializeField] private NpcIntent currentIntent = NpcIntent.Neutro;
    [SerializeField] private NpcIntent lastValidIntent = NpcIntent.Neutro;

    private NavMeshAgent agent;
    private Vector3 initialPosition;
    private Transform requestedMissionTarget;
    private Transform[] activeMissionSequence;
    private float destinationTimer;
    private float conversationCooldownTimer;
    private float waypointPauseTimer;
    private int currentMissionIndex;
    private bool waitingAtWaypoint;
    private bool returningToStart;
    private bool hasGreetedThisEncounter;
    private bool missionArrived;

    public NpcIntent CurrentIntent => currentIntent;
    public NpcIntent LastValidIntent => lastValidIntent;

    public event Action<NpcIntent> OnIntentChanged;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();

        if (player == null)
        {
            GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
            if (playerObj != null)
                player = playerObj.transform;
        }

        if (dialogue == null)
            dialogue = GetComponent<NpcDialogue>();
    }

    private void Start()
    {
        initialPosition = transform.position;
        currentIntent = NpcIntent.Neutro;
        lastValidIntent = NpcIntent.Neutro;
        OnIntentChanged?.Invoke(currentIntent);
    }

    private void Update()
    {
        if (conversationCooldownTimer > 0f)
            conversationCooldownTimer -= Time.deltaTime;

        HandleConversationTrigger();
        UpdateDeterministicBehavior();
    }

    /// <summary>
    /// Aplica uma intencao validada proveniente do LLM e atualiza o registro da ultima intencao valida.
    /// </summary>
    public void ApplyValidIntent(NpcIntent intent)
    {
        if (returningToStart && intent == NpcIntent.Neutro)
        {
            lastValidIntent = intent;
            return;
        }

        returningToStart = false;
        lastValidIntent = intent;
        SetCurrentIntentInternal(intent);
    }

    /// <summary>
    /// Define uma plataforma especifica solicitada pelo jogador (0 = Plataforma 1, 1 = Plataforma 2, 2 = Plataforma 3)
    /// para o modo Missao. Passe -1 para limpar.
    /// </summary>
    public void SetRequestedPlatformIndex(int zeroBasedIndex)
    {
        if (missionTargets != null && zeroBasedIndex >= 0 && zeroBasedIndex < missionTargets.Length)
            requestedMissionTarget = missionTargets[zeroBasedIndex];
        else
            requestedMissionTarget = null;
    }

    /// <summary>
    /// Finaliza a missao apos o jogador tocar as 3 plataformas na ordem correta,
    /// retornando ao comportamento Neutro sem sobrescrever lastValidIntent.
    /// </summary>
    public void CompleteMission()
    {
        requestedMissionTarget = null;
        returningToStart = false;
        SetCurrentIntentInternal(NpcIntent.Neutro);
    }

    /// <summary>
    /// Quando o jogador toca as plataformas na ordem errada, Ian retorna a sua posicao inicial.
    /// </summary>
    public void ReturnToStartPosition()
    {
        requestedMissionTarget = null;
        returningToStart = true;
        currentIntent = NpcIntent.Neutro;
        missionArrived = false;
        waitingAtWaypoint = false;
        waypointPauseTimer = 0f;
        destinationTimer = 0f;

        if (agent != null && agent.isOnNavMesh)
        {
            agent.isStopped = false;
            agent.SetDestination(initialPosition);
        }

        OnIntentChanged?.Invoke(currentIntent);
    }

    /// <summary>
    /// Transicao de seguranca em caso de falha de comunicacao: retorna ao comportamento Neutro
    /// sem sobrescrever o registro da ultima intencao valida recebida do LLM.
    /// </summary>
    public void ApplySafetyFallbackToNeutro()
    {
        returningToStart = false;
        SetCurrentIntentInternal(NpcIntent.Neutro);
    }

    private void SetCurrentIntentInternal(NpcIntent newIntent)
    {
        currentIntent = newIntent;
        missionArrived = false;
        waitingAtWaypoint = false;
        waypointPauseTimer = 0f;
        currentMissionIndex = 0;
        destinationTimer = 0f;

        if (agent != null && agent.isOnNavMesh)
        {
            switch (currentIntent)
            {
                case NpcIntent.Neutro:
                    agent.isStopped = false;
                    break;
                case NpcIntent.Alerta:
                    agent.isStopped = true;
                    agent.ResetPath();
                    break;
                case NpcIntent.Missao:
                    RefreshActiveMissionSequence();
                    bool waitChatClose = chatUI != null && chatUI.IsOpen;
                    agent.isStopped = waitChatClose;
                    if (!waitChatClose)
                    {
                        Transform firstTarget = GetCurrentMissionTarget();
                        if (firstTarget != null)
                            agent.SetDestination(firstTarget.position);
                    }
                    break;
            }
        }

        OnIntentChanged?.Invoke(currentIntent);
    }

    private void UpdateDeterministicBehavior()
    {
        if (agent == null || !agent.isOnNavMesh)
            return;

        if (returningToStart)
        {
            TickReturnToStart();
            return;
        }

        switch (currentIntent)
        {
            case NpcIntent.Neutro:
                TickNeutroFollow();
                break;
            case NpcIntent.Alerta:
                TickAlertaGuard();
                break;
            case NpcIntent.Missao:
                TickMissaoGuide();
                break;
        }
    }

    private void TickReturnToStart()
    {
        agent.isStopped = false;
        destinationTimer -= Time.deltaTime;
        if (destinationTimer <= 0f)
        {
            destinationTimer = destinationUpdateInterval;
            if (!agent.hasPath || Vector3.Distance(agent.destination, initialPosition) > 0.25f)
                agent.SetDestination(initialPosition);
        }

        if (!agent.pathPending && agent.hasPath && agent.remainingDistance <= Mathf.Max(agent.stoppingDistance, missionArrivalTolerance))
        {
            returningToStart = false;
            agent.isStopped = true;
            agent.ResetPath();
        }
    }

    private void TickNeutroFollow()
    {
        if (player == null)
            return;

        float dist = Vector3.Distance(transform.position, player.position);
        if (dist <= followDistance)
        {
            if (!agent.isStopped)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }
            FaceTarget(player.position);
            return;
        }

        agent.isStopped = false;
        destinationTimer -= Time.deltaTime;
        if (destinationTimer <= 0f)
        {
            destinationTimer = destinationUpdateInterval;
            agent.SetDestination(player.position);
        }
    }

    private void TickAlertaGuard()
    {
        if (!agent.isStopped)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }

        if (player != null)
            FaceTarget(player.position);
    }

    private void TickMissaoGuide()
    {
        if (chatUI != null && chatUI.IsOpen)
        {
            if (!agent.isStopped)
                agent.isStopped = true;
            if (player != null)
                FaceTarget(player.position);
            return;
        }

        Transform activeTarget = GetCurrentMissionTarget();
        if (activeTarget == null)
            return;

        if (missionArrived)
        {
            if (!agent.isStopped)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }
            return;
        }

        if (waitingAtWaypoint)
        {
            if (!agent.isStopped)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }

            waypointPauseTimer -= Time.deltaTime;
            if (waypointPauseTimer <= 0f)
            {
                waitingAtWaypoint = false;
                currentMissionIndex++;
                Transform nextTarget = GetCurrentMissionTarget();
                if (nextTarget != null)
                {
                    agent.isStopped = false;
                    agent.SetDestination(nextTarget.position);
                }
                else
                {
                    missionArrived = true;
                }
            }
            return;
        }

        agent.isStopped = false;
        destinationTimer -= Time.deltaTime;
        if (destinationTimer <= 0f)
        {
            destinationTimer = destinationUpdateInterval;
            if (!agent.hasPath || Vector3.Distance(agent.destination, activeTarget.position) > 0.25f)
                agent.SetDestination(activeTarget.position);
        }

        if (!agent.pathPending && agent.hasPath && agent.remainingDistance <= Mathf.Max(agent.stoppingDistance, missionArrivalTolerance))
        {
            if (HasNextMissionWaypoint())
            {
                waitingAtWaypoint = true;
                waypointPauseTimer = Mathf.Max(0f, waypointPauseDuration);
                agent.isStopped = true;
                agent.ResetPath();
            }
            else
            {
                missionArrived = true;
                agent.isStopped = true;
                agent.ResetPath();
            }
        }
    }

    private void RefreshActiveMissionSequence()
    {
        if (missionManager != null)
        {
            Transform[] ordered = missionManager.GetOrderedTargets();
            if (ordered != null && ordered.Length > 0)
            {
                activeMissionSequence = ordered;
                return;
            }
        }

        activeMissionSequence = missionTargets;
    }

    private Transform GetCurrentMissionTarget()
    {
        if (requestedMissionTarget != null)
            return requestedMissionTarget;

        Transform[] seq = (activeMissionSequence != null && activeMissionSequence.Length > 0)
            ? activeMissionSequence
            : missionTargets;

        if (seq != null && seq.Length > 0)
        {
            while (currentMissionIndex < seq.Length && seq[currentMissionIndex] == null)
                currentMissionIndex++;

            if (currentMissionIndex < seq.Length)
                return seq[currentMissionIndex];

            return null;
        }

        return missionTarget;
    }

    private bool HasNextMissionWaypoint()
    {
        if (requestedMissionTarget != null)
            return false;

        Transform[] seq = (activeMissionSequence != null && activeMissionSequence.Length > 0)
            ? activeMissionSequence
            : missionTargets;

        if (seq == null || seq.Length == 0)
            return false;

        for (int i = currentMissionIndex + 1; i < seq.Length; i++)
        {
            if (seq[i] != null)
                return true;
        }

        return false;
    }

    private void HandleConversationTrigger()
    {
        if (player == null || dialogue == null)
            return;

        bool chatOpen = chatUI != null && chatUI.IsOpen;
        float distanceToPlayer = Vector3.Distance(transform.position, player.position);

        // Permite abrir/reabrir manualmente com a tecla E quando proximo e o chat estiver fechado
        if (!chatOpen && distanceToPlayer <= interactRadius && IsInteractPressed())
        {
            OpenConversation();
            return;
        }

        // Abertura automatica unica por aproximacao (evita reabertura repetida enquanto proximo)
        if (!chatOpen && distanceToPlayer <= talkRadius)
        {
            if (!hasGreetedThisEncounter && conversationCooldownTimer <= 0f)
            {
                OpenConversation();
                hasGreetedThisEncounter = true;
                conversationCooldownTimer = conversationCooldown;
            }
        }
        else if (distanceToPlayer > talkRadius + 0.7f)
        {
            hasGreetedThisEncounter = false;
        }
    }

    private void OpenConversation()
    {
        if (player != null)
            FaceTarget(player.position);

        if (chatUI != null)
            chatUI.OpenChat();

        if (!dialogue.HasActiveSession)
            dialogue.StartConversation();
    }

    private static bool IsInteractPressed()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
            return keyboard.eKey.wasPressedThisFrame;

        return Input.GetKeyDown(KeyCode.E);
    }

    private void FaceTarget(Vector3 targetPosition)
    {
        Vector3 direction = targetPosition - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f)
            return;

        Quaternion targetRotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, alertRotationSpeed * Time.deltaTime);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, talkRadius);

        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(transform.position, followDistance);

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, interactRadius);

        if (missionTargets != null && missionTargets.Length > 0)
        {
            Gizmos.color = new Color(1f, 0.65f, 0f);
            Transform prev = null;
            for (int i = 0; i < missionTargets.Length; i++)
            {
                Transform wp = missionTargets[i];
                if (wp == null) continue;
                Gizmos.DrawWireSphere(wp.position, 0.7f);
                if (prev != null)
                    Gizmos.DrawLine(prev.position + Vector3.up * 0.2f, wp.position + Vector3.up * 0.2f);
                prev = wp;
            }
        }
    }
}
