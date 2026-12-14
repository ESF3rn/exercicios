using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gerencia a sequencia aleatoria das 3 plataformas da missao deterministica:
/// - Laranja ao tocar cada plataforma;
/// - Verde em todas e fim da missao se as 3 forem tocadas na ordem correta;
/// - Vermelho em todas e retorno de Ian a posicao inicial se a ordem estiver errada.
/// </summary>
public sealed class MissionSequenceManager : MonoBehaviour
{
    [Header("Referencias")]
    [SerializeField] private Transform player;
    [SerializeField] private NpcNavMeshController navController;
    [SerializeField] private NpcDialogue dialogue;
    [SerializeField] private MissionPlatform[] platforms;

    [Header("Configuracao")]
    [SerializeField] private float touchRadius = 1.4f;
    [SerializeField] private float wrongOrderResetDelay = 2.5f;
    [SerializeField] private string[] platformNames =
    {
        "Mirante da Aurora",
        "Bastiao do Escudo",
        "Torre do Crepusculo"
    };

    [Header("Cores das Plataformas")]
    [SerializeField] private Color defaultColor = new Color(0.95f, 0.82f, 0.15f);
    [SerializeField] private Color touchedColor = new Color(1.0f, 0.5f, 0.05f);
    [SerializeField] private Color successColor = new Color(0.18f, 0.8f, 0.44f);
    [SerializeField] private Color failColor = new Color(0.91f, 0.3f, 0.24f);

    private readonly List<int> visitedOrder = new();
    private int[] correctOrder;
    private bool isCompleted;
    private bool isResettingAfterFail;
    private float resetTimer;

    public bool IsCompleted => isCompleted;

    private void Awake()
    {
        if (player == null)
        {
            GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
            if (playerObj != null)
                player = playerObj.transform;
        }

        if (dialogue == null)
            dialogue = FindFirstObjectByType<NpcDialogue>();
    }

    private void Start()
    {
        EnsureOrderGenerated();
        ResetPlatformsVisual();
    }

    private void Update()
    {
        if (platforms == null || platforms.Length == 0 || player == null)
            return;

        if (isCompleted)
            return;

        if (isResettingAfterFail)
        {
            resetTimer -= Time.deltaTime;
            if (resetTimer <= 0f)
            {
                isResettingAfterFail = false;
                visitedOrder.Clear();
                ResetPlatformsVisual();
            }
            return;
        }

        for (int i = 0; i < platforms.Length; i++)
        {
            MissionPlatform platform = platforms[i];
            if (platform == null)
                continue;

            int idx = platform.PlatformIndex;
            if (visitedOrder.Contains(idx))
                continue;

            if (HorizontalDistance(player.position, platform.transform.position) <= touchRadius)
            {
                visitedOrder.Add(idx);
                platform.SetColor(touchedColor);

                if (visitedOrder.Count >= platforms.Length)
                {
                    EvaluateSequence();
                }
                break;
            }
        }
    }

    public string GetPlatformDisplayName(int zeroBasedIndex)
    {
        string pointName = (platformNames != null && zeroBasedIndex >= 0 && zeroBasedIndex < platformNames.Length && !string.IsNullOrWhiteSpace(platformNames[zeroBasedIndex]))
            ? platformNames[zeroBasedIndex]
            : $"Ponto {zeroBasedIndex + 1}";

        return $"{zeroBasedIndex + 1} - {pointName}";
    }

    public string GetSecretOrderText()
    {
        EnsureOrderGenerated();
        if (correctOrder == null || correctOrder.Length == 0)
            return "Indefinida";

        string[] parts = new string[correctOrder.Length];
        for (int i = 0; i < correctOrder.Length; i++)
            parts[i] = GetPlatformDisplayName(correctOrder[i]);

        return string.Join(" -> ", parts);
    }

    public Transform[] GetOrderedTargets()
    {
        if (platforms == null || platforms.Length == 0)
            return System.Array.Empty<Transform>();

        EnsureOrderGenerated();

        Transform[] ordered = new Transform[correctOrder.Length];
        for (int i = 0; i < correctOrder.Length; i++)
        {
            int targetIdx = correctOrder[i];
            ordered[i] = FindPlatformTransformByIndex(targetIdx);
        }
        return ordered;
    }

    private void EnsureOrderGenerated()
    {
        int count = platforms != null ? platforms.Length : 0;
        if (correctOrder == null || correctOrder.Length != count)
            GenerateRandomOrder();
    }

    private void GenerateRandomOrder()
    {
        int count = platforms != null ? platforms.Length : 0;
        correctOrder = new int[count];
        for (int i = 0; i < count; i++)
            correctOrder[i] = platforms[i] != null ? platforms[i].PlatformIndex : i;

        // Fisher-Yates shuffle
        for (int i = count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            int tmp = correctOrder[i];
            correctOrder[i] = correctOrder[j];
            correctOrder[j] = tmp;
        }

        if (count > 0)
            Debug.Log("[MissionSequenceManager] Ordem aleatoria gerada: " + FormatOrder(correctOrder), this);
    }

    private void EvaluateSequence()
    {
        bool allCorrect = correctOrder != null && visitedOrder.Count == correctOrder.Length;
        if (allCorrect)
        {
            for (int i = 0; i < correctOrder.Length; i++)
            {
                if (visitedOrder[i] != correctOrder[i])
                {
                    allCorrect = false;
                    break;
                }
            }
        }

        if (allCorrect)
        {
            isCompleted = true;
            SetAllPlatformsColor(successColor);
            Debug.Log("[MissionSequenceManager] Ordem correta! Missao cumprida.", this);
            if (navController != null)
                navController.CompleteMission();
            if (dialogue != null)
                dialogue.AnnounceMissionOutcome(true);
        }
        else
        {
            isResettingAfterFail = true;
            resetTimer = wrongOrderResetDelay;
            SetAllPlatformsColor(failColor);
            Debug.Log("[MissionSequenceManager] Ordem incorreta! Luan retornando a posicao inicial.", this);
            if (navController != null)
                navController.ReturnToStartPosition();
            if (dialogue != null)
                dialogue.AnnounceMissionOutcome(false);
        }
    }

    private void ResetPlatformsVisual()
    {
        SetAllPlatformsColor(defaultColor);
    }

    private void SetAllPlatformsColor(Color color)
    {
        if (platforms == null)
            return;

        for (int i = 0; i < platforms.Length; i++)
        {
            if (platforms[i] != null)
                platforms[i].SetColor(color);
        }
    }

    private Transform FindPlatformTransformByIndex(int index)
    {
        for (int i = 0; i < platforms.Length; i++)
        {
            if (platforms[i] != null && platforms[i].PlatformIndex == index)
                return platforms[i].transform;
        }
        return null;
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    private string FormatOrder(int[] order)
    {
        string[] labels = new string[order.Length];
        for (int i = 0; i < order.Length; i++)
            labels[i] = GetPlatformDisplayName(order[i]);
        return string.Join(" -> ", labels);
    }
}
