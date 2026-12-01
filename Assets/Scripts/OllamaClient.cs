using System;
using System.Collections;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

// ローカルのOllama（Gemma）にHTTPで質問を送るクラス
public class OllamaClient : MonoBehaviour
{
    public string url = "http://localhost:11434/api/chat";
    public string model = "gemma4:e4b";
    [Range(0f, 1.5f)] public float temperature = 0.7f;
    public int contextLength = 8192;
    public int timeoutSeconds = 180;
    [Tooltip("0ならランダム。数字を入れると同じ質問に同じ答えが返りやすくなる（再現用）")]
    public int seed = 0;

    [Serializable] class ChatMessage { public string role; public string content; }
    [Serializable] class ChatResponse { public ChatMessage message; }

    // formatSchemaJson: 返してほしいJSONの形（JSON Schema）。null なら普通の文章で返る
    public IEnumerator Chat(string system, string user, string formatSchemaJson, int maxTokens,
                            Action<string> onDone, Action<string> onError)
    {
        var opts = new StringBuilder();
        opts.Append("{\"temperature\":").Append(temperature.ToString(CultureInfo.InvariantCulture));
        opts.Append(",\"num_ctx\":").Append(contextLength);
        opts.Append(",\"num_predict\":").Append(maxTokens);
        if (seed != 0) opts.Append(",\"seed\":").Append(seed);
        opts.Append("}");

        string body =
            "{" +
            "\"model\":" + Q(model) + "," +
            "\"stream\":false," +
            "\"think\":false," +
            (string.IsNullOrEmpty(formatSchemaJson) ? "" : "\"format\":" + formatSchemaJson + ",") +
            "\"options\":" + opts + "," +
            "\"messages\":[" +
                "{\"role\":\"system\",\"content\":" + Q(system) + "}," +
                "{\"role\":\"user\",\"content\":" + Q(user) + "}" +
            "]}";

        using (var req = new UnityWebRequest(url, "POST"))
        {
            req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
            req.timeout = timeoutSeconds;

            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                onError?.Invoke(req.error + " " + req.downloadHandler.text);
                yield break;
            }

            ChatResponse resp = null;
            try { resp = JsonUtility.FromJson<ChatResponse>(req.downloadHandler.text); }
            catch (Exception e) { onError?.Invoke("応答の読み取りに失敗: " + e.Message); yield break; }

            if (resp == null || resp.message == null) { onError?.Invoke("空の応答: " + req.downloadHandler.text); yield break; }
            onDone?.Invoke(resp.message.content);
        }
    }

    static string Q(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (char c in s)
        {
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) sb.AppendFormat("\\u{0:x4}", (int)c);
                    else sb.Append(c);
                    break;
            }
        }
        return sb.Append('"').ToString();
    }
}
