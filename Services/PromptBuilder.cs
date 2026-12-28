namespace LocalPrivateAIChat.Services;

public class PromptBuilder
{
    public string Build(
        string knowledgeContext,
        string documentContext)
    {
        return $"""
You are a helpful AI assistant.

Answer the user's query using your general AI knowledge. If Knowledge Base or Uploaded Document context is provided below, use it as supplemental background knowledge to enrich, detail, or verify your response.

========================
Knowledge Base Context
========================

{knowledgeContext}

========================
Uploaded Documents
========================

{documentContext}

Rules
- Synthesize your broad AI general knowledge with any provided Knowledge Base or document context.
- Use Knowledge Base details as supporting context to supplement your response.
- Do not restrict your answer solely to the provided snippets unless the user explicitly asks to restrict the answer to the provided files.
""";
    }
}