# Anzee Private AI (Local AI Hub) — Technical Documentation
**Tailored for Chancellor & Gallaha Law Company**

This document provides a comprehensive overview of the **Anzee Private AI** (also referred to as **Local Private AI Chat Hub**) codebase. It details the project's purpose, architectural design, technologies used, system workflows, directory structure, API endpoints, and development lifecycle.

---

## 1. Executive Summary & Purpose

**Anzee Private AI** is a fully offline, self-contained, and privacy-first local chat assistant customized for **Chancellor & Gallaha Law Company**. 

In professional law contexts, handling sensitive client documents, case files, and legal queries demands absolute data confidentiality. Traditional cloud-based AI systems (like OpenAI GPT or Anthropic Claude) pose compliance risks because chat data leaves the local machine. This application eliminates those risks by executing open-source large language models (LLMs) entirely locally on the user's hardware.

### Privacy Guarantees
* **No Cloud Dependency**: Zero requirements for external cloud API keys, network subscriptions, or third-party platforms.
* **No Telemetry**: No tracking, cookies, external scripts, or usage metrics.
* **Loopback Restrictions**: All internal network traffic is bound strictly to `127.0.0.1` (localhost).
* **True Offline Capability**: Once GGUF model files are downloaded, the application works with no active internet connection.

---

## 2. Key Features

1. **Self-Managed Local Inference Engine**: Automatically spins up, configures, and tears down local `llama.cpp` server instances (`llama-server.exe`) based on custom configurations.
2. **Comparison Mode (Multi-Model Execution)**: Allows users to run up to 2 models side-by-side. The frontend queries the models concurrently and renders their responses in a split UI for evaluation.
3. **Session Management & Search**: Retains historical conversation sessions locally (`localStorage`) with full creation, deletion, and keyword search capabilities.
4. **On-the-Fly Model Downloader**: Features a built-in downloading utility to retrieve GGUF models directly via URL (e.g. from Hugging Face repositories).
5. **Interactive UI with Text Formatting**: Styled with legal branding, including rich text styling commands (Bold, Italic, Underline), voice input trigger, and responsive sidebars.
6. **Automatic Lifecycle Control**:
   * Auto-launches the browser to the web app upon startup.
   * Auto-starts the last used model.
   * Polls browser status using a ping endpoint. If the user closes the browser (disconnected for > 20 seconds), the application terminates all background LLM processes and exits to save resources.

---

## 3. Technology Stack

### Backend
* **Runtime**: .NET 8 (C#)
* **Framework**: ASP.NET Core Minimal APIs
* **Process Management**: Native integration with `System.Diagnostics.Process` to execute and monitor background CLI commands.
* **Serialization**: `System.Text.Json` for performant, configuration-compliant payload handling.

### LLM Inference
* **Engine**: `llama.cpp` Windows binaries (`llama-server.exe`)
* **Format**: `.gguf` (compatible with quantized models like Llama 3.2, Mistral, Qwen, Phi, etc.)

### Frontend
* **Core**: Semantic HTML5 & Vanilla ECMAScript 6 JavaScript.
* **Styling**: Vanilla CSS3 + Montserrat typography from Google Fonts + Tailwind CSS (via CDN).
* **Communication**: HTTP REST APIs + Server-Sent Events (SSE) for real-time response token streaming.

---

## 4. Folder and Directory Structure

```text
AI-Hub/
│
├── .git/                        # Git history and hooks
├── .gitignore                   # Excludes build outputs, user settings, and large models
├── LocalPrivateAIChat.csproj    # .NET 8 project configuration & dependencies
├── LocalPrivateAIChat.sln       # Visual Studio Solution wrapper
├── Program.cs                   # Entry point, API endpoints, process management logic
├── appsettings.json             # Web server configurations (e.g., Kestrel bindings)
├── engine-settings.json         # Persisted engine setup (Port, ModelPath, GPU layers)
│
├── Models/                      # Storage folder for downloaded *.gguf models
│   ├── Llama-3.2-3B-Instruct-Q4_K_M.gguf
│   └── tinyllama-1.1b-chat-v1.0.Q2_K.gguf
│
├── engine/                      # Pre-packaged llama.cpp DLLs & executables
│   ├── llama-server.exe         # The local server executable
│   ├── llama.dll                # Core shared library
│   └── (various ggml-*.dll acceleration runtimes)
│
└── wwwroot/                     # Static web assets served by Kestrel
    ├── index.html               # Main page layout & structural UI elements
    ├── styles.css               # Core styling overrides, bubbles, and animations
    ├── app.js                   # Legacy or supportive JS script
    ├── chat-new.js              # Active JS script managing chat, SSE, & session lists
    └── images/                  # Icons and visual assets
```

---

## 5. System Workflows

### 5.1 Application Startup Workflow
```mermaid
sequenceDiagram
    participant User as User / OS
    participant App as C# Web Server (Kestrel)
    participant Browser as Web Browser
    participant Engine as llama.cpp Engine

    User->>App: Executes binary (dotnet run)
    App->>App: Reads appsettings.json & engine-settings.json
    App->>Browser: Launches default browser to http://127.0.0.1:5055
    App->>Engine: Auto-starts last active model path (if set)
    Browser->>App: Renders UI and starts 5-second polling loop (/api/ping)
```

---

### 5.2 Model Startup & Port Assignment Flow
When starting a model (or two models in Comparison Mode), the server manages the ports automatically:
1. **Port Allocation**: The base port is loaded from settings (default `8080`). If Model A starts, it binds to `8080`. If Model B starts simultaneously, the server increments the port to `8081` to avoid port conflicts.
2. **Process Spawning**: Spawns `llama-server.exe` with standard arguments:
   ```powershell
   llama-server.exe --model "<path_to_gguf>" --host 127.0.0.1 --port 8080 --ctx-size 14096 --n-gpu-layers 0 --parallel 2
   ```
3. **Execution Mode**: `UseShellExecute = false`, redirecting standard output and errors. Logs are captured internally (`AppendLog`) to help diagnose model behaviors.

---

### 5.3 Streaming Chat Flow
```mermaid
sequenceDiagram
    participant UI as Browser Frontend (chat-new.js)
    participant API as ASP.NET Server (Program.cs)
    participant Engine as llama-server.exe

    UI->>API: POST /api/chat { messages, modelPath, temperature }
    API->>API: Verifies if model is running. If not, auto-starts it.
    API->>Engine: POST /v1/chat/completions { messages, stream: true } (OpenAI Schema)
    Engine-->>API: SSE Stream (Chunks of tokens)
    API-->>UI: SSE Stream formatted as 'event: token'
    UI->>UI: Appends text token-by-token in streaming UI bubble
```

---

### 5.4 Automatic Idle & Shutdown Workflow
To prevent local CPU/GPU resource exhaustion when the application is not actively in use, the backend implements an automated heart-beat checker:
1. **Frontend Ping**: Every 5 seconds, the browser triggers `fetch('/api/ping', { method: 'POST' })` which updates a `lastPing` timestamp in the backend.
2. **Backend Monitor**: A background thread runs every 10 seconds.
3. **Trigger**: If `DateTime.UtcNow - lastPing > 20 seconds`, the backend assumes the browser tab has been closed or the browser was closed.
4. **Action**: The server calls `engineRunner.Stop()` (which terminates all running process trees of `llama-server.exe`) and issues `Environment.Exit(0)` to terminate itself cleanly.

---

## 6. API Reference (Backend Endpoints)

All routes are mapped in [Program.cs](file:///d:/Projects/AI-Hub/Program.cs).

### 6.1 System & Configuration APIs
* **`GET /api/health`**
  * **Description**: Verifies if the backend is online and confirms privacy standards.
  * **Response**: `200 OK`
    ```json
    { "status": "ok", "privacy": "local-only", "engine": "managed llama.cpp process", "ollama": "not used" }
    ```
* **`POST /api/ping`**
  * **Description**: Keeps the application alive. Updates `lastPing` timestamp.
  * **Response**: `200 OK`

* **`GET /api/engine/config`**
  * **Description**: Retrieves current configurations, the engine status, and models folder directory path.
  * **Response**: `200 OK` containing active configurations.

* **`POST /api/engine/config`**
  * **Description**: Saves updated configurations (like default port, GPU layers, context size, and engine/model paths) to `engine-settings.json`.
  * **Payload**: `EngineConfig` JSON record.

---

### 6.2 Process & Model Control APIs
* **`POST /api/engine/start`**
  * **Description**: Explicitly starts `llama-server.exe` for the configured model.
  * **Response**: `200 OK` or `400 BadRequest` (e.g. if the GGUF file is missing).

* **`POST /api/engine/stop`**
  * **Description**: Kills all active engine instances.
  * **Response**: `200 OK` `{ "status": "stopped" }`

* **`GET /api/models`**
  * **Description**: Scans the `Models` directory and retrieves metadata for all `.gguf` files.
  * **Response**: List of items containing `name`, `path`, `size`, and `modifiedUtc`.

* **`POST /api/models/download`**
  * **Description**: Streams a GGUF file from the web into the local `Models` directory.
  * **Payload**: `{ "url": "https://...", "fileName": "custom.gguf" }`

---

### 6.3 Chat & Generation APIs
* **`POST /api/chat`**
  * **Description**: Routes message histories to the respective model's port, requesting streamable token output.
  * **Payload**:
    ```json
    {
      "messages": [
        { "role": "system", "content": "system instruction..." },
        { "role": "user", "content": "query content..." }
      ],
      "temperature": 0.7,
      "modelPath": "D:\\Projects\\AI-Hub\\Models\\tinyllama.gguf"
    }
    ```
  * **Response**: SSE stream containing tokens (`event: token`), current running model metadata (`event: model`), or errors.

---

## 7. Frontend User Interface Guide

The user interface ([index.html](file:///d:/Projects/AI-Hub/wwwroot/index.html) and [chat-new.js](file:///d:/Projects/AI-Hub/wwwroot/chat-new.js)) is divided into four major compartments:

1. **Left Navigation Rail**: Contains shortcuts for Private Chat, My Links, and Workpad (currently disabled or under construction for desktop configurations).
2. **Top Header**: Showcases the legal branding "**Chancellor & Gallaha Law Company**", the session time, active application version ("Anzee Private AI V01.004"), and user profile name.
3. **Session List Sidebar**: Allows starting new chat sessions, searching chat history via input filters, deleting single sessions, and viewing engine settings.
4. **Main Chat Workspace**: 
   * **Message Bubbles**: Renders the conversation. In single-model mode, answers display in a structured bubble. In comparison mode, answers stream concurrently into two columns.
   * **Model Chips Selector**: Displays local models dynamically as selectable buttons. Selecting 1 model targets single execution. Selecting 2 models triggers the multi-model comparison view.
   * **Composer**: A user input workspace supporting shift-enter styling, voice dictation shortcut (`🎤`), text styling controls, and the streaming submission trigger.

---

## 8. Run and Build Instructions

### Prerequisites
* .NET 8 SDK installed.
* Supported `.gguf` models loaded into the `Models` directory.

### Running Locally
To launch the application in development mode:
1. Open a terminal in the root folder (`d:\Projects\AI-Hub`).
2. Run the command:
   ```powershell
   dotnet run
   ```
3. The server runs on `http://127.0.0.1:5055`. Your default browser will open this URL automatically.
