using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace CRM.EndPoint.FrontEnd.Models.Ai;

public class AiGapgptResult<T> {
    public bool Success { get; init; }
    public T Data { get; init; }
    public string Error { get; init; }
    public double? ElapsedSeconds { get; init; }
}

public class AiGapgptModel {
    public List<Choice> Choices { get; init; }

    [JsonPropertyName("usage")]
    public AiGapgptUsage Usage { get; init; }
}

public class AiGapgptUsage {
    [JsonPropertyName("prompt_tokens")]
    public int? PromptTokens { get; init; }

    [JsonPropertyName("completion_tokens")]
    public int? CompletionTokens { get; init; }

    [JsonPropertyName("total_tokens")]
    public int? TotalTokens { get; init; }
}

public class Choice {
    public Message Message { get; set; }

    [JsonPropertyName("finish_reason")]
    public string FinishReason { get; set; }
}

public class Message {
    public string Role { get; set; }
    public string Content { get; set; }
}

public class SummaryModel {
    [JsonPropertyName("summary")] public string Summary { get; init; }

    [JsonPropertyName("customer")] public string Customer { get; init; }

    [JsonPropertyName("product")] public string Product { get; init; }

    [JsonPropertyName("callEvaluation")] public CallEvaluationModel CallEvaluation { get; init; }
}

public class CallEvaluationModel {
    [JsonPropertyName("agentReview")] public string AgentReview { get; set; }

    [JsonPropertyName("customerReview")] public string CustomerReview { get; set; }

    [JsonPropertyName("agentScore")] public int? AgentScore { get; set; }

    [JsonPropertyName("customerScore")] public int? CustomerScore { get; set; }
}