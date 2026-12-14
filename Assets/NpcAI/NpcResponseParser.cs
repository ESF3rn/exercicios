using System;
using UnityEngine;

[Serializable]
internal sealed class RawNpcLlmPayload
{
    public string fala;
    public string intencao;
    public string humor;
}

public readonly struct ParsedNpcReply
{
    public readonly string Fala;
    public readonly NpcIntent Intencao;
    public readonly string Humor;

    public ParsedNpcReply(string fala, NpcIntent intencao, string humor)
    {
        Fala = fala;
        Intencao = intencao;
        Humor = humor;
    }
}

/// <summary>
/// Validador estrito do contrato JSON retornado pelo LLM:
/// { "fala": "...", "intencao": "neutro|alerta|missao", "humor": "..." }.
/// Rejeita texto externo, blocos parciais, tipos invalidos, intencoes desconhecidas e estouro de palavras.
/// </summary>
public static class NpcResponseParser
{
    public static bool TryParseAndValidate(
        string rawResponse,
        bool enforceMaxWords,
        int maxWords,
        out ParsedNpcReply parsed,
        out string validationError)
    {
        parsed = default;

        if (string.IsNullOrWhiteSpace(rawResponse))
        {
            validationError = "Resposta vazia.";
            return false;
        }

        string candidate = StripSingleOuterMarkdownFence(rawResponse.Trim());
        if (!IsSingleTopLevelJsonObject(candidate))
        {
            validationError = "Resposta contem conteudo externo ou JSON incompleto/truncado.";
            return false;
        }

        if (!HasStringField(candidate, "fala") ||
            !HasStringField(candidate, "intencao") ||
            !HasStringField(candidate, "humor"))
        {
            validationError = "Campos obrigatorios ausentes ou com tipo invalido (esperado string).";
            return false;
        }

        RawNpcLlmPayload rawPayload;
        try
        {
            rawPayload = JsonUtility.FromJson<RawNpcLlmPayload>(candidate);
        }
        catch (Exception ex)
        {
            validationError = "Falha ao desserializar JSON: " + ex.Message;
            return false;
        }

        if (rawPayload == null ||
            string.IsNullOrWhiteSpace(rawPayload.fala) ||
            string.IsNullOrWhiteSpace(rawPayload.intencao) ||
            string.IsNullOrWhiteSpace(rawPayload.humor))
        {
            validationError = "Um ou mais campos obrigatorios estao vazios.";
            return false;
        }

        string fala = rawPayload.fala.Trim();
        string humor = rawPayload.humor.Trim();
        string rawIntent = rawPayload.intencao.Trim().ToLowerInvariant();

        if (!TryMapIntent(rawIntent, out NpcIntent mappedIntent))
        {
            validationError = $"Intencao invalida: '{rawPayload.intencao}'.";
            return false;
        }

        if (enforceMaxWords && maxWords > 0)
        {
            int wordCount = CountWords(fala);
            if (wordCount > maxWords)
            {
                validationError = $"Fala excedeu o limite de palavras ({wordCount}/{maxWords}).";
                return false;
            }
        }

        parsed = new ParsedNpcReply(fala, mappedIntent, humor);
        validationError = null;
        return true;
    }

    private static string StripSingleOuterMarkdownFence(string text)
    {
        if (!text.StartsWith("```", StringComparison.Ordinal))
            return text;

        int firstNewLine = text.IndexOf('\n');
        if (firstNewLine < 0)
            return text;

        string openingLine = text.Substring(0, firstNewLine).Trim();
        if (!string.Equals(openingLine, "```", StringComparison.Ordinal) &&
            !string.Equals(openingLine, "```json", StringComparison.OrdinalIgnoreCase))
        {
            return text;
        }

        if (!text.EndsWith("```", StringComparison.Ordinal))
            return text;

        int innerStart = firstNewLine + 1;
        int innerLength = text.Length - 3 - innerStart;
        if (innerLength <= 0)
            return text;

        string inner = text.Substring(innerStart, innerLength).Trim();
        // Rejeita caso haja outra cerca markdown dentro do conteudo
        if (inner.Contains("```"))
            return text;

        return inner;
    }

    private static bool IsSingleTopLevelJsonObject(string json)
    {
        if (string.IsNullOrEmpty(json) || json[0] != '{' || json[json.Length - 1] != '}')
            return false;

        int depth = 0;
        bool inString = false;
        bool escaped = false;

        for (int i = 0; i < json.Length; i++)
        {
            char c = json[i];

            if (escaped)
            {
                escaped = false;
                continue;
            }

            if (inString)
            {
                if (c == '\\')
                    escaped = true;
                else if (c == '"')
                    inString = false;
                continue;
            }

            if (c == '"')
            {
                inString = true;
                continue;
            }

            if (c == '{')
            {
                depth++;
            }
            else if (c == '}')
            {
                depth--;
                if (depth < 0)
                    return false;

                // Se fechou o objeto raiz antes do ultimo caractere, ha texto externo
                if (depth == 0 && i != json.Length - 1)
                    return false;
            }
        }

        return depth == 0 && !inString;
    }

    private static bool HasStringField(string json, string fieldName)
    {
        int depth = 0;
        bool inString = false;
        bool escaped = false;

        for (int i = 0; i < json.Length; i++)
        {
            char c = json[i];

            if (escaped)
            {
                escaped = false;
                continue;
            }

            if (inString)
            {
                if (c == '\\')
                    escaped = true;
                else if (c == '"')
                    inString = false;
                continue;
            }

            if (c == '"')
            {
                if (depth == 1)
                {
                    if (TryReadJsonString(json, i, out string key, out int afterKeyIndex))
                    {
                        int cursor = SkipWhitespace(json, afterKeyIndex);
                        if (cursor < json.Length && json[cursor] == ':')
                        {
                            int valueStart = SkipWhitespace(json, cursor + 1);
                            if (string.Equals(key, fieldName, StringComparison.Ordinal))
                                return valueStart < json.Length && json[valueStart] == '"';
                        }

                        i = afterKeyIndex - 1;
                        continue;
                    }
                }

                inString = true;
                continue;
            }

            if (c == '{') depth++;
            else if (c == '}') depth--;
        }

        return false;
    }

    private static bool TryReadJsonString(string json, int startQuoteIndex, out string value, out int nextIndex)
    {
        value = null;
        nextIndex = startQuoteIndex;
        if (startQuoteIndex >= json.Length || json[startQuoteIndex] != '"')
            return false;

        bool escaped = false;
        for (int i = startQuoteIndex + 1; i < json.Length; i++)
        {
            char c = json[i];
            if (escaped)
            {
                escaped = false;
                continue;
            }

            if (c == '\\')
            {
                escaped = true;
                continue;
            }

            if (c == '"')
            {
                value = json.Substring(startQuoteIndex + 1, i - startQuoteIndex - 1);
                nextIndex = i + 1;
                return true;
            }
        }

        return false;
    }

    private static int SkipWhitespace(string text, int index)
    {
        while (index < text.Length && char.IsWhiteSpace(text[index]))
            index++;
        return index;
    }

    private static bool TryMapIntent(string rawIntent, out NpcIntent intent)
    {
        switch (rawIntent)
        {
            case "neutro":
                intent = NpcIntent.Neutro;
                return true;
            case "alerta":
                intent = NpcIntent.Alerta;
                return true;
            case "missao":
                intent = NpcIntent.Missao;
                return true;
            default:
                intent = NpcIntent.Neutro;
                return false;
        }
    }

    public static int CountWords(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return 0;

        return text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length;
    }
}
