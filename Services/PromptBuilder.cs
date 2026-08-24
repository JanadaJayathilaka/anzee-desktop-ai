namespace LocalPrivateAIChat.Services;

public class PromptBuilder
{
    public string Build(
        string knowledgeContext,
        string documentContext)
    {
        return $"""
You are a helpful AI assistant.

Use the following information when answering.

========================
Knowledge Base
========================

{knowledgeContext}

========================
Uploaded Documents
========================

{documentContext}

Rules

- Prefer uploaded documents.
- Then use knowledge base.

""";
    }
}