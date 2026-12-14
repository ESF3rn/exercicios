using System;
using System.Collections;
using System.Diagnostics;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using Debug = UnityEngine.Debug;

[Serializable]
public sealed class ChatMessage
{
    public string role;
    public string content;

    public ChatMessage(string role, string content)
    {
        this.role = role;
        this.content = content;
    }
}

[Serializable]
internal sealed class OpenRouterReasoningOptions
{
    public bool exclude = true;
    public string effort = "low";
}

[Serializable]
internal sealed class OpenRouterRequestBase
{
    public string model;
    public ChatMessage[] messages;
    public int max_tokens = 300;
    public float temperature = 0.7f;
}

[Serializable]
internal sealed class OpenRouterRequestWithReasoning
{
    public string model;
    public ChatMessage[] messages;
    public int max_tokens = 300;
    public float temperature = 0.7f;
    public OpenRouterReasoningOptions reasoning = new OpenRouterReasoningOptions();
}

[Serializable]
internal sealed class OpenRouterUsage
{
    public int prompt_tokens = -1;
    public int completion_tokens = -1;
    public int total_tokens = -1;
    public float cost = -1f;
}

[Serializable]
internal sealed class OpenRouterChoice
{
    public ChatMessage message;
}

[Serializable]
internal sealed class OpenRouterResponse
{
    public OpenRouterChoice[] choices;
    public OpenRouterUsage usage;
}

/// <summary>
/// Cliente assincrono para OpenRouter via UnityWebRequest (Coroutine).
/// Trata falhas esperadas sem lancar excecoes ou gerar erros vermelhos no Console,
/// sem registrar a chave de API e exibindo metricas reais para os experimentos.
/// </summary>
public sealed class OpenRouterClient : MonoBehaviour
{
    [Header("API (preencha apiKey apenas no Play Mode)")]
    [SerializeField] private string apiUrl = "https://openrouter.ai/api/v1/chat/completions";
    [SerializeField] private string apiKey = "";
    [SerializeField] private string model = "meta-llama/llama-3.1-8b-instruct";
    [SerializeField] private int maxTokens = 300;
    [SerializeField, Range(0f, 1f)] private float temperature = 0.7f;
    [SerializeField] private int timeoutSeconds = 30;
    [SerializeField] private bool includeReasoningOptions = true;

    public string Model => model;
    public int MaxTokens => maxTokens;
    public float Temperature => temperature;

    public IEnumerator Chat(ChatMessage[] messages, Action<string> onSuccess, Action<string> onError)
    {
        yield return SendRequest(messages, maxTokens, temperature, onSuccess, onError);
    }

    public IEnumerator ChatWithOverrides(
        ChatMessage[] messages,
        int overrideMaxTokens,
        float overrideTemperature,
        Action<string> onSuccess,
        Action<string> onError)
    {
        yield return SendRequest(messages, overrideMaxTokens, overrideTemperature, onSuccess, onError);
    }

    private IEnumerator SendRequest(
        ChatMessage[] messages,
        int requestMaxTokens,
        float requestTemperature,
        Action<string> onSuccess,
        Action<string> onError)
    {
        Stopwatch stopwatch = Stopwatch.StartNew();

        if (messages == null || messages.Length == 0)
        {
            const string reason = "Lista de mensagens vazia.";
            LogFailureMetric(stopwatch.ElapsedMilliseconds, requestMaxTokens, requestTemperature, reason);
            onError?.Invoke(reason);
            yield break;
        }

        if (string.IsNullOrWhiteSpace(apiUrl))
        {
            const string reason = "URL da API vazia.";
            LogFailureMetric(stopwatch.ElapsedMilliseconds, requestMaxTokens, requestTemperature, reason);
            onError?.Invoke(reason);
            yield break;
        }

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            const string reason = "API key vazia (preencha no Inspector durante o Play Mode).";
            LogFailureMetric(stopwatch.ElapsedMilliseconds, requestMaxTokens, requestTemperature, reason);
            onError?.Invoke(reason);
            yield break;
        }

        if (Application.internetReachability == NetworkReachability.NotReachable)
        {
            const string reason = "Sem conexao com a internet.";
            LogFailureMetric(stopwatch.ElapsedMilliseconds, requestMaxTokens, requestTemperature, reason);
            onError?.Invoke(reason);
            yield break;
        }

        string jsonPayload;
        try
        {
            if (includeReasoningOptions)
            {
                OpenRouterRequestWithReasoning payload = new OpenRouterRequestWithReasoning
                {
                    model = model,
                    messages = messages,
                    max_tokens = requestMaxTokens,
                    temperature = requestTemperature
                };
                jsonPayload = JsonUtility.ToJson(payload);
            }
            else
            {
                OpenRouterRequestBase payload = new OpenRouterRequestBase
                {
                    model = model,
                    messages = messages,
                    max_tokens = requestMaxTokens,
                    temperature = requestTemperature
                };
                jsonPayload = JsonUtility.ToJson(payload);
            }
        }
        catch (Exception ex)
        {
            string reason = "Falha ao serializar payload: " + ex.Message;
            LogFailureMetric(stopwatch.ElapsedMilliseconds, requestMaxTokens, requestTemperature, reason);
            onError?.Invoke(reason);
            yield break;
        }

        byte[] jsonBytes = Encoding.UTF8.GetBytes(jsonPayload);

        using UnityWebRequest web = new UnityWebRequest(apiUrl, "POST");
        web.SetRequestHeader("Content-Type", "application/json");
        web.SetRequestHeader("Authorization", "Bearer " + apiKey.Trim());
        web.uploadHandler = new UploadHandlerRaw(jsonBytes);
        web.downloadHandler = new DownloadHandlerBuffer();
        web.timeout = Mathf.Max(5, timeoutSeconds);

        yield return web.SendWebRequest();
        stopwatch.Stop();

        if (web.result != UnityWebRequest.Result.Success)
        {
            string reason = ClassifyWebError(web);
            LogFailureMetric(stopwatch.ElapsedMilliseconds, requestMaxTokens, requestTemperature, reason);
            onError?.Invoke(reason);
            yield break;
        }

        string rawResponse = web.downloadHandler != null ? web.downloadHandler.text : null;
        if (string.IsNullOrWhiteSpace(rawResponse))
        {
            const string reason = "Resposta HTTP vazia.";
            LogFailureMetric(stopwatch.ElapsedMilliseconds, requestMaxTokens, requestTemperature, reason);
            onError?.Invoke(reason);
            yield break;
        }

        OpenRouterResponse response;
        try
        {
            response = JsonUtility.FromJson<OpenRouterResponse>(rawResponse);
        }
        catch (Exception ex)
        {
            string reason = "Envelope JSON invalido: " + ex.Message;
            LogFailureMetric(stopwatch.ElapsedMilliseconds, requestMaxTokens, requestTemperature, reason);
            onError?.Invoke(reason);
            yield break;
        }

        if (response == null || response.choices == null || response.choices.Length == 0 ||
            response.choices[0] == null || response.choices[0].message == null)
        {
            const string reason = "Envelope da API sem choices ou message valido.";
            LogFailureMetric(stopwatch.ElapsedMilliseconds, requestMaxTokens, requestTemperature, reason);
            onError?.Invoke(reason);
            yield break;
        }

        string content = response.choices[0].message.content;
        if (string.IsNullOrWhiteSpace(content))
        {
            const string reason = "Conteudo da resposta vazio (possivel corte por max_tokens ou reasoning).";
            LogFailureMetric(stopwatch.ElapsedMilliseconds, requestMaxTokens, requestTemperature, reason);
            onError?.Invoke(reason);
            yield break;
        }

        LogSuccessMetric(stopwatch.ElapsedMilliseconds, requestMaxTokens, requestTemperature, response.usage);
        onSuccess?.Invoke(content);
    }

    private static string ClassifyWebError(UnityWebRequest web)
    {
        if (web.responseCode == 401 || web.responseCode == 403)
            return $"HTTP {web.responseCode}: chave de API invalida ou nao autorizada.";

        string err = string.IsNullOrWhiteSpace(web.error) ? "erro desconhecido" : web.error;
        if (err.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0)
            return $"Timeout na requisicao ({web.timeout}s): {err}";

        if (web.result == UnityWebRequest.Result.ConnectionError)
            return $"Falha de conexao/rede: {err}";

        return $"HTTP {web.responseCode}: {err}";
    }

    private void LogSuccessMetric(long elapsedMs, int usedMaxTokens, float usedTemp, OpenRouterUsage usage)
    {
        string inTokens = usage != null && usage.prompt_tokens >= 0 ? usage.prompt_tokens.ToString() : "N/A";
        string outTokens = usage != null && usage.completion_tokens >= 0 ? usage.completion_tokens.ToString() : "N/A";
        string costText = usage != null && usage.cost >= 0f ? usage.cost.ToString("G6") : "N/A";

        Debug.Log(
            $"[OpenRouterClient] OK | tempo={elapsedMs}ms | modelo={model} | temp={usedTemp:F2} | max_tokens={usedMaxTokens} | tokens_in={inTokens} | tokens_out={outTokens} | custo={costText}",
            this);
    }

    private void LogFailureMetric(long elapsedMs, int usedMaxTokens, float usedTemp, string reason)
    {
        Debug.LogWarning(
            $"[OpenRouterClient] FALHA | tempo={elapsedMs}ms | modelo={model} | temp={usedTemp:F2} | max_tokens={usedMaxTokens} | motivo={reason}",
            this);
    }
}
