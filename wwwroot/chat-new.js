// =====================================================
// UI INITIALIZATION
// =====================================================




document
    .getElementById("settingsToggle")
    ?.addEventListener("click", () => {

        document
            .getElementById("settingsPanel")
            ?.classList.toggle("hidden");
    });



const popup = document.getElementById("desktopPopup");
const popupTitle = document.getElementById("popupTitle");
const popupMessage = document.getElementById("popupMessage");

function showPopup(title, message) {
    popupTitle.textContent = title;
    popupMessage.textContent = message;
    popup.classList.remove("hidden");
}

document.getElementById("privateChatBtn")?.addEventListener("click", () => {
    showPopup(
        "",
        "Private Chat is not available in the Desktop version."
    );
});

document.getElementById("myLinksBtn")?.addEventListener("click", () => {
    showPopup(
        "",
        "My Links is currently under construction."
    );
});

document.getElementById("workpadBtn")?.addEventListener("click", () => {
    showPopup(
        "",
        "Workpad is currently under construction."
    );
});

document.getElementById("closeDesktopPopup")?.addEventListener("click", () => {
    popup.classList.add("hidden");
});

popup?.addEventListener("click", (e) => {
    if (e.target === popup) {
        popup.classList.add("hidden");
    }
});




const uploadDocumentBtn =
    document.getElementById("uploadDocumentBtn");

const documentFile =
    document.getElementById("documentFile");

const imageFile =
    document.getElementById("imageFile");

const attachMenu =
    document.getElementById("attachMenu");

// Show/Hide attachment menu
uploadDocumentBtn?.addEventListener("click", (e) => {

    e.stopPropagation();

    attachMenu.classList.toggle("hidden");

});


// download engines - modal starts here

const downloadDesktopBtn = document.getElementById("downloadDesktopBtn");
const downloadPageModal = document.getElementById("downloadPageModal");
const downloadPageFrame = document.getElementById("downloadPageFrame");
const closeDownloadPageModal = document.getElementById("closeDownloadPageModal");

const downloadPageWindow = document.getElementById("downloadPageWindow");
const downloadPageHeader = document.getElementById("downloadPageHeader");

let isDraggingDownloadWindow = false;
let downloadOffsetX = 0;
let downloadOffsetY = 0;


// ---------------------------------------------------------
// Open download modal
// ---------------------------------------------------------

downloadDesktopBtn?.addEventListener("click", function () {

    // Load download website
    downloadPageFrame.src = "http://127.0.0.1:5500/index.html";

    // Position window on the right side
    downloadPageWindow.style.right = "15px";
    downloadPageWindow.style.left = "auto";
    downloadPageWindow.style.top = "50%";
    downloadPageWindow.style.transform = "translateY(-50%)";
    downloadPageWindow.style.margin = "0";

    // Show modal
    downloadPageModal.classList.remove("hidden");
});


// ---------------------------------------------------------
// Close download modal
// ---------------------------------------------------------

closeDownloadPageModal?.addEventListener("click", function () {

    downloadPageModal.classList.add("hidden");

    // Clear iframe
    downloadPageFrame.src = "about:blank";
});


// ---------------------------------------------------------
// Start dragging
// ---------------------------------------------------------

downloadPageHeader?.addEventListener("mousedown", function (e) {

    // Don't drag when clicking close button
    if (e.target.closest("#closeDownloadPageModal")) {
        return;
    }

    isDraggingDownloadWindow = true;

    const rect = downloadPageWindow.getBoundingClientRect();

    downloadOffsetX = e.clientX - rect.left;
    downloadOffsetY = e.clientY - rect.top;

    // Switch from centered positioning
    // to normal left/top positioning
    downloadPageWindow.style.left = `${rect.left}px`;
    downloadPageWindow.style.top = `${rect.top}px`;
    downloadPageWindow.style.transform = "none";
    downloadPageWindow.style.margin = "0";

    document.body.style.userSelect = "none";
});


// ---------------------------------------------------------
// Drag window
// ---------------------------------------------------------

document.addEventListener("mousemove", function (e) {

    if (!isDraggingDownloadWindow) {
        return;
    }

    let left = e.clientX - downloadOffsetX;
    let top = e.clientY - downloadOffsetY;

    const rect = downloadPageWindow.getBoundingClientRect();

    // Keep at least 50px of the window visible
    const minVisible = 50;

    left = Math.max(
        -rect.width + minVisible,
        Math.min(left, window.innerWidth - minVisible)
    );

    top = Math.max(
        0,
        Math.min(top, window.innerHeight - minVisible)
    );

    downloadPageWindow.style.left = `${left}px`;
    downloadPageWindow.style.top = `${top}px`;
});


// ---------------------------------------------------------
// Stop dragging
// ---------------------------------------------------------

document.addEventListener("mouseup", function () {

    if (!isDraggingDownloadWindow) {
        return;
    }

    isDraggingDownloadWindow = false;
    document.body.style.userSelect = "";
});


// download engines - modal ends here

// Open document picker
document
    .getElementById("attachDocument")
    ?.addEventListener("click", () => {

        attachMenu.classList.add("hidden");

        documentFile.click();

    });

// Open image picker
document
    .getElementById("attachImage")
    ?.addEventListener("click", () => {

        attachMenu.classList.add("hidden");

        imageFile.click();

    });

// Hide menu when clicking anywhere else
document.addEventListener("click", () => {

    attachMenu.classList.add("hidden");

});

documentFile?.addEventListener("change", () => {

    const files = Array.from(documentFile.files || []);

    if (!files.length)
        return;

    pendingDocuments.push(...files);

    renderPendingDocuments();

    // Allow selecting the same file again
    documentFile.value = "";
});

imageFile?.addEventListener("change", () => {

    const files = Array.from(imageFile.files || []);

    if (!files.length)
        return;

    pendingImages.push(...files);

    renderPendingImages();

    updateVisionSupport();

    // Allow selecting the same image again
    imageFile.value = "";
});

async function uploadPendingImages(sessionId, userMessageId) {

    const uploaded = [];

    for (const file of pendingImages) {

        const formData = new FormData();

        formData.append("file", file);
        formData.append("sessionId", sessionId);
        formData.append("userMessageId", userMessageId);

        const response = await fetch("/api/images/upload", {
            method: "POST",
            body: formData
        });

        if (!response.ok) {

            const error = await response.text();

            throw new Error(error);
        }

        const result = await response.json();

        console.log("Uploaded image:", result);

        uploaded.push(result);
    }

    return uploaded;
}

async function uploadPendingDocuments(sessionId, userMessageId) {

    const uploaded = [];

    for (const file of pendingDocuments) {

        const formData = new FormData();

        formData.append("file", file);
        formData.append("sessionId", sessionId);
        formData.append("userMessageId", userMessageId);

        const response = await fetch("/api/documents/upload", {
            method: "POST",
            body: formData
        });

        if (!response.ok) {

            const error = await response.text();

            throw new Error(error);
        }

        const result = await response.json();

        console.log("Uploaded document:", result);

        uploaded.push(result);
    }

    return uploaded;
}



function renderPendingImages() {

    const container =
        document.getElementById("pendingImages");

    container.innerHTML = "";

    pendingImages.forEach((file, index) => {

        const chip =
            document.createElement("div");

        chip.className =
            "pendingAttachmentChip";

        chip.innerHTML = `
            <span>🖼️</span>
            <span>${escapeHtml(file.name)}</span>

            <button
                class="removePendingAttachment"
                type="button">
                ✕
            </button>
        `;

        chip
            .querySelector(".removePendingAttachment")
            .addEventListener("click", () => {

                pendingImages.splice(index, 1);

                renderPendingImages();
                updateVisionSupport();
            });

        container.appendChild(chip);
    });
}

function renderPendingDocuments() {

    const container =
        document.getElementById("pendingDocuments");

    container.innerHTML = "";

    pendingDocuments.forEach((file, index) => {

        const chip =
            document.createElement("div");

        chip.className =
            "pendingAttachmentChip";

        chip.innerHTML = `
            <span>📄</span>
            <span>${escapeHtml(file.name)}</span>

            <button
                class="removePendingAttachment"
                type="button">
                ✕
            </button>
        `;

        chip
            .querySelector(".removePendingAttachment")
            .addEventListener("click", () => {

                pendingDocuments.splice(index, 1);

                renderPendingDocuments();
            });

        container.appendChild(chip);
    });
}


incognitoToggle?.addEventListener("change", () => {
    incognitoMode = !incognitoToggle.checked;

    console.log(
        "Save Chat History:",
        incognitoToggle.checked ? "ON" : "OFF"
    );
});



const WorkpadButton = function (context) {
    const ui = $.summernote.ui;

    return ui.button({
        contents: `
            <img src="/images/getfromworkpad.png"
                 style="width:16px;height:20px;">
        `,
        tooltip: 'Get from Workpad',
        click: function () {

            if (isListening) {



            } else {



            }

        }


    }).render();

};





const MicButton = function (context) {

    const ui = $.summernote.ui;

    return ui.button({

        contents: `
            <img id="voiceMicIcon"src="/images/mic.png"style="width:16px;height:20px;scale:.8;">
        `,

        tooltip: "Voice Input",

        click: function () {

            if (isListening)
                stopVoiceInput();
            else
                startVoiceInput();

        }

    }).render();
};

window.addEventListener("offline", () => {

    if (isListening)
        stopVoiceInput();

    alert("Voice input requires an Internet connection.");

});



$(document).ready(function () {
    initializeKnowledgeToggles();

    $('#prompt').summernote({
        placeholder: 'Type in your question here',
        tabsize: 2,
        fontFamily: "'Montserrat', sans-serif",
        height: 110,

        disableResizeEditor: true,

        buttons: { mic: MicButton, workpad: WorkpadButton },

        toolbar: [
            ['style', ['clear']],
            ['font', ['bold', 'italic', 'underline', 'strikethrough']],
            ['color', ['color']],
            ['para', ['ul', 'ol', 'paragraph']],
            ['table', ['table']],
            ['insert', ['link', 'hr']],
            ['view', ['codeview',]],
            ['workpad', ['workpad']],
            ['voice', ['mic']]
        ],
        callbacks: {
    onKeydown: function (e) {

        // No model selected
        if (
            !selectedModels[0] &&
            !selectedModels[1]
        ) {
            e.preventDefault();
            e.stopPropagation();
            return false;
        }

        // Enter = Send
        if (
            e.key === "Enter" &&
            !e.shiftKey
        ) {
            e.preventDefault();

            $("#send").trigger("click");
        }
    },

    onPaste: function (e) {

    const clipboardData =
        e.originalEvent?.clipboardData ||
        e.clipboardData;

    if (!clipboardData) {
        return;
    }

    const imageItems = Array.from(
        clipboardData.items || []
    ).filter(item =>
        item.kind === "file" &&
        item.type.startsWith("image/")
    );

    // ==========================================
    // IMAGE PASTE
    // ==========================================
    if (imageItems.length > 0) {

        e.preventDefault();

        imageItems.forEach((item, index) => {

            const blob = item.getAsFile();

            if (!blob) {
                return;
            }

            const extension =
                blob.type.split("/")[1] || "png";

            const file = new File(
                [blob],
                `pasted-image-${Date.now()}-${index}.${extension}`,
                {
                    type: blob.type,
                    lastModified: Date.now()
                }
            );

            pendingImages.push(file);
        });

        // Show as attachment
        renderPendingImages();

        // Update vision support
        updateVisionSupport();

        // ------------------------------------------
        // IMPORTANT:
        // Summernote still inserts the pasted image
        // into the editor after this callback.
        // Remove that inserted image.
        // ------------------------------------------
        setTimeout(() => {

            $('.note-editable img').remove();

            // Also make sure editor doesn't retain
            // an empty image paragraph.
            $('.note-editable p:empty').remove();

        }, 50);

        return false;
    }

    // ==========================================
    // NORMAL TEXT PASTE
    // ==========================================

    e.preventDefault();

    const text =
        clipboardData.getData("text/plain");

    if (text) {
        $('#prompt').summernote(
            'insertText',
            text
        );
    }

    return false;
},

    onChange: function () {
        updateVisionSupport();
    }
}
    });

    $('.note-editable').css({
        'font-family': "'Montserrat', sans-serif",
        'font-size': '14px'
    });


    $(document).on(
    "beforeinput",
    ".note-editable",
    function (e) {

        if (
            !selectedModels[0] &&
            !selectedModels[1]
        ) {

            e.preventDefault();

            return false;
        }
    }
);

    $('.note-editable').on('keydown', function (e) {

        if (!selectedModels[0] && !selectedModels[1]) {
            e.preventDefault();
            return;
        }

        if (e.key === 'Enter' && !e.shiftKey) {

            e.preventDefault();

            sendMessage();
        }

        

    });

    // $('.note-editable').on('paste', function (e) {

    //     if (!selectedModels[0] && !selectedModels[1]) {
    //         e.preventDefault();
    //         return;
    //     }

    //     e.preventDefault();

    //     const text =
    //         (e.originalEvent || e)
    //             .clipboardData
    //             .getData('text/plain');

    //     document.execCommand(
    //         'insertText',
    //         false,
    //         text
    //     );
    // });
    updateModelSelectionState();
});

window.getSummernoteContent = function () {
    return $('#prompt').summernote('code');
};

window.clearSummernote = function () {
    $('#prompt').summernote('reset');
};








const STORAGE_KEY = "local_ai_hub";

async function requestJson(url, options = {}) {
    const response = await fetch(url, {
        headers: {
            "Content-Type": "application/json"
        },
        ...options
    });

    if (!response.ok) {
        const errorText = await response.text();
        throw new Error(errorText || "Request failed.");
    }

    return response.json();
}

function normalizeConversationMessages(conversation) {
    if (!Array.isArray(conversation)) {
        return [];
    }

    return conversation.map(item => ({
        question: item.question || "",
        answer: item.answer || "",
        model: item.model,
        timestamp: item.timestamp || item.createdAt,
        responses: item.responses || undefined,
        documents: item.documents || [],
        images: item.images || []
    }));
}

// -----------------------------------------------------
// DOM REFERENCES
// -----------------------------------------------------

const sessionList = document.getElementById("sessionList");
const searchInput = document.getElementById("searchInput");
const newSessionBtn = document.getElementById("newSessionBtn");
const clearChatsBtn = document.getElementById("clearChatsBtn");
const exportSessionBtn = document.getElementById("exportSessionBtn");
const messagesContainer = document.getElementById("messages");
const emptyState = document.getElementById("emptyState");
const chatTitle = document.getElementById("chatTitle");

const promptInput = document.getElementById("prompt");
const sendButton = document.getElementById("send");

const modelSlots = document.getElementById("modelSlots");
const activeModel = document.getElementById("activeModel");
const outgoingKnowledgeToggle = document.getElementById("outgoingKnowledgeToggle");
const incomingKnowledgeToggle = document.getElementById("incomingKnowledgeToggle");



function initializeKnowledgeToggles() {
    storeKnowledge = true;
    useKnowledgeContext = true;

    if (outgoingKnowledgeToggle) {
        outgoingKnowledgeToggle.checked = true;
        outgoingKnowledgeToggle.addEventListener("change", () => {
            storeKnowledge = outgoingKnowledgeToggle.checked;
        });
    }

    if (incomingKnowledgeToggle) {
        incomingKnowledgeToggle.checked = true;
        incomingKnowledgeToggle.addEventListener("change", () => {
            useKnowledgeContext = incomingKnowledgeToggle.checked;
        });
    }
}

// -----------------------------------------------------
// STATE
// -----------------------------------------------------

let sessions = [];
let currentSessionId = null;

let availableModels = [];

let selectedModels = [null, null];

function saveSelectedModels() {
    localStorage.setItem(
        "aiHubSelectedModels",
        JSON.stringify(selectedModels)
    );
}

function loadSelectedModels() {
    try {
        const saved = localStorage.getItem("aiHubSelectedModels");

        if (saved) {
            const parsed = JSON.parse(saved);

            if (Array.isArray(parsed)) {
                selectedModels = [
                    parsed[0] || null,
                    parsed[1] || null
                ];
            }
        }
    }
    catch (error) {
        console.error(
            "Failed to restore selected models:",
            error
        );

        selectedModels = [null, null];
    }
}

let storeKnowledge = true;
let useKnowledgeContext = true;

let isGenerating = false;

let sortDescending = true;

let composerExpanded = false;
let pendingDocuments = [];
let pendingImages = [];

let incognitoMode = false;

function resetPendingAttachments() {

    pendingDocuments = [];
    pendingImages = [];

    if (documentFile) {
        documentFile.value = "";
    }

    if (imageFile) {
        imageFile.value = "";
    }

    renderPendingDocuments();
    renderPendingImages();



    updateVisionSupport();
}

// function createIncognitoSession() {
//     const now = new Date().toISOString();

//     return {
//         id: `incognito-${Date.now()}-${Math.random().toString(16).slice(2)}`,
//         title: "Incognito Chat",
//         createdAt: now,
//         updatedAt: now,
//         messages: [],
//         isIncognito: true
//     };
// }

function ensureIncognitoSession() {
    const existing = sessions.find(session => session.isIncognito);

    if (existing) {
        currentSessionId = existing.id;
        return existing;
    }

    const session = createIncognitoSession();

    sessions = [session, ...sessions.filter(item => !item.isIncognito)];
    currentSessionId = session.id;

    return session;
}

// function setIncognitoMode(enabled) {
//     incognitoMode = Boolean(enabled);

//     if (!incognitoMode) {
//         // exitIncognitoMode();
//         return;
//     }

//     // ensureIncognitoSession();
//     renderSessions();
//     renderChat();
//     updateComposerPosition();
// }


function exitIncognitoMode(nextSessionId = null) {
    resetPendingAttachments();
    incognitoMode = false;



    sessions = sessions.filter(session => !session.isIncognito);

    if (nextSessionId && sessions.some(session => session.id === nextSessionId)) {
        currentSessionId = nextSessionId;
    } else if (sessions.length > 0) {
        currentSessionId = sessions[0].id;
    } else {
        currentSessionId = null;
    }

    renderSessions();
    renderChat();
    updateComposerPosition();
}

// ===============================
// Voice Recognition
// ===============================

let recognition = null;
let isListening = false;

if ("webkitSpeechRecognition" in window || "SpeechRecognition" in window) {

    const SpeechRecognition =
        window.SpeechRecognition ||
        window.webkitSpeechRecognition;

    recognition = new SpeechRecognition();

    recognition.continuous = true;
    recognition.interimResults = true;
    recognition.lang = "en-US";

}


// -----------------------------------------------------
// SESSION HELPERS
// -----------------------------------------------------

function getCurrentSession() {
    return sessions.find(
        s => s.id === currentSessionId
    );
}

function updateComposerPosition() {

    const composer =
        document.getElementById("chatComposer");

    const messages =
        document.getElementById("messages");

    const session =
        getCurrentSession();

    if (!composer || !messages) return;

    if (!session || session.messages.length === 0) {

        composer.classList.add(
            "chatComposerCentered"
        );

        messages.style.display = "none";

    } else {

        composer.classList.remove(
            "chatComposerCentered"
        );

        messages.style.display = "block";
    }
}
async function saveSessions() {
    const session = getCurrentSession();

    if (!session || session.isIncognito || incognitoMode) {
        return;
    }

    try {
        await fetch(`/api/chat/session/${encodeURIComponent(session.id)}`, {
            method: "PUT",
            headers: {
                "Content-Type": "application/json"
            },
            body: JSON.stringify({ title: session.title || "Untitled Chat" })
        });
    }
    catch (error) {
        console.error("Failed to sync session title", error);
    }
}

async function loadSessions() {
    if (incognitoMode) {
        // ensureIncognitoSession();
        renderSessions();
        renderChat();
        return;
    }

    try {
        const loadedSessions = await requestJson("/api/chat/sessions");

        const sessionListData = Array.isArray(loadedSessions) ? loadedSessions : [];

        const hydratedSessions = [];

        for (const session of sessionListData) {
            const conversation = await requestJson(`/api/chat/session/${encodeURIComponent(session.id)}/messages`);
            hydratedSessions.push({
                ...session,
                messages: normalizeConversationMessages(conversation)
            });
        }

        sessions = hydratedSessions;

        if (!sessions.length) {
            await createSession();
            return;
        }

        if (!currentSessionId || !sessions.some(s => s.id === currentSessionId)) {
            currentSessionId = sessions[0].id;
        }

        renderSessions();
        renderChat();
    }
    catch (error) {
        console.error("Failed to load sessions", error);
        await createSession();
    }
}

async function createSession() {
    resetPendingAttachments();



    const session = {
        title: "",
        createdAt: new Date().toISOString(),
        updatedAt: new Date().toISOString(),
        messages: []
    };

    try {
        const created = await requestJson("/api/chat/session", {
            method: "POST",
            body: JSON.stringify(session)
        });

        console.log("Created Session:", created);

        session.id = created.id;
        session.title = created.title || session.title;
        session.createdAt = created.createdAt || session.createdAt;
        session.updatedAt = created.updatedAt || session.updatedAt;
    }
    catch (error) {
        console.error("Failed to create session", error);
        return;
    }

    sessions = [session, ...sessions.filter(s => s.id !== session.id)];
    currentSessionId = session.id;

    updateComposerPosition();
    renderSessions();
    renderChat();
}

async function deleteSession(id) {

    try {

        const response = await fetch(
            `/api/chat/session/${encodeURIComponent(id)}`,
            {
                method: "DELETE"
            }
        );

        if (!response.ok) {

            const errorText = await response.text();

            throw new Error(
                errorText ||
                `Delete failed (${response.status}).`
            );
        }

        sessions = sessions.filter(
            s => s.id !== id
        );

        if (!sessions.length) {
            await createSession();

            showSessionNotification(
                "Session deleted successfully."
            );

            return;
        }

        if (currentSessionId === id) {
            currentSessionId = sessions[0].id;
        }

        renderSessions();
        renderChat();

        showSessionNotification(
            "Session deleted successfully."
        );

    }
    catch (error) {

        console.error(
            "Failed to delete session:",
            error
        );

        showSessionNotification(
            "Failed to delete session.",
            true
        );

    }
}


function startVoiceInput() {

    // Browser support
    if (!recognition) {
        alert("Speech Recognition is not supported in this browser.");
        return;
    }

    // Internet check
    if (!navigator.onLine) {
        alert("Voice input requires an Internet connection.");
        return;
    }

    if (isListening)
        return;

    recognition.lang = "en-US";

    recognition.onstart = function () {

        isListening = true;

        // Make mic red
        $("#voiceMicIcon").attr("src", "/images/mic-active.png");
    };

    recognition.onend = function () {

        isListening = false;

        $("#voiceMicIcon").attr("src", "/images/mic.png");
    };

    recognition.onerror = function (e) {

        isListening = false;

        $("#voiceMicIcon").attr("src", "/images/mic.png");

        if (e.error === "network") {

            alert("Voice input requires an Internet connection.");
        }
    };

    recognition.onresult = function (event) {

        let finalTranscript = "";

        for (let i = event.resultIndex; i < event.results.length; i++) {

            if (event.results[i].isFinal) {
                finalTranscript += event.results[i][0].transcript + " ";
            }

        }

        if (finalTranscript.length > 0) {

            let current = $("#prompt").summernote("code");

            if (current === "<p><br></p>")
                current = "";

            $("#prompt").summernote(
                "code",
                current + finalTranscript
            );
        }
    };

    recognition.start();
}


function stopVoiceInput() {

    if (recognition && isListening) {

        recognition.stop();
    }

}


// -----------------------------------------------------
// SESSION LIST UI
// -----------------------------------------------------

function formatSessionDate(dateString) {

    const date =
        typeof dateString === "string" &&
            dateString.includes("T")
            ? new Date(dateString)
            : new Date(Number(dateString));

    const year =
        date.getFullYear();

    const month =
        date.toLocaleString("en-US", {
            month: "short"
        });

    const day =
        String(date.getDate())
            .padStart(2, "0");

    const weekday =
        date.toLocaleString("en-US", {
            weekday: "short"
        });

    const time =
        date.toLocaleString("en-US", {
            hour: "numeric",
            minute: "2-digit",
            hour12: true
        });

    return `${year} ${month} ${day} ${weekday} | ${time}`;
}


function formatMessageTimestamp(dateString) {

    const date = new Date(dateString);

    const year = date.getFullYear();

    const month = date.toLocaleString("en-US", {
        month: "short"
    });

    const day = String(date.getDate()).padStart(2, "0");

    const weekday = date.toLocaleString("en-US", {
        weekday: "short"
    });

    const time = date.toLocaleString("en-US", {
        hour: "numeric",
        minute: "2-digit",
        hour12: true
    });

    return `${year} ${month} ${day} ${weekday} | ${time}`;
}


const filterBtn =
    document.getElementById(
        "filterBtn"
    );

filterBtn?.addEventListener(
    "click",
    () => {

        sortDescending =
            !sortDescending;

        renderSessions();

        filterBtn.title =
            sortDescending
                ? "Newest First"
                : "Oldest First";
    }
);


function updateClock() {

    const now = new Date();

    const formatted =
        `${now.getFullYear()} ` +
        `${now.toLocaleString("en-US", { month: "short" })} ` +
        `${String(now.getDate()).padStart(2, "0")} ` +
        `${now.toLocaleString("en-US", { weekday: "short" })} | ` +
        `${now.toLocaleString("en-US", {
            hour: "numeric",
            minute: "2-digit",
            hour12: true
        })}`;

    document.getElementById("sessionTimestamp").textContent =
        formatted;
}

updateClock();
setInterval(updateClock, 1000);



function getSessionFirstMessageTime(session) {

    if (session.messages.length > 0) {
        return session.messages[0].timestamp;
    }

    return session.createdAt;
}



function renderSessions() {

    sessionList.innerHTML = "";

    sessions.sort((a, b) => {

        const dateA = new Date(getSessionFirstMessageTime(a));

        const dateB = new Date(getSessionFirstMessageTime(b));

        return sortDescending
            ? dateB - dateA
            : dateA - dateB;
    });



    // const search =
    //     searchInput.value
    //         .trim()
    //         .toLowerCase();

    // const visibleSessions = sessions.filter(s =>
    //     s.messages.length > 0 &&
    //     s.title.toLowerCase().includes(search)
    // );


    const rawSearch = searchInput.value.trim().toLowerCase();


    const keywords = rawSearch
        .split("++")
        .map(x => x.trim())
        .filter(x => x.length > 0);

    const visibleSessions = sessions.filter(session => {

        if (session.isIncognito) {
            return true;
        }

        if (session.messages.length === 0)
            return false;

        // Searchable text
        const searchableText = [
            session.title,
            ...session.messages.map(m => m.question || ""),
            ...session.messages.map(m => m.answer || "")
        ]
            .join(" ")
            .toLowerCase();

        // No search -> show all
        if (keywords.length === 0)
            return true;

        // Match ANY keyword
        return keywords.some(keyword =>
            searchableText.includes(keyword)
        );
    });

    // Show placeholder until sessions exist
    if (visibleSessions.length === 0) {
        sessionList.innerHTML = `
            <div class="flex flex-col items-center justify-center h-full text-slate-400 text-sm px-4">
                <p>No history to display</p>
                
            </div>
        `;
        return;
    }
    visibleSessions.forEach(session => {

        const div = document.createElement("div");

        div.className =
            "session" +
            (session.id === currentSessionId ? " active" : "");

        div.innerHTML = `
<div class="sessionContent">

    <div class="sessionText">
        <div class="sessionTitle">
            ${escapeHtml(session.title)}
        </div>

        <div class="sessionDate">
            ${session.messages.length > 0
                ? formatSessionDate(getSessionFirstMessageTime(session))
                : ""}
        </div>
    </div>

    <button
        class="editSessionBtn"
        data-id="${session.id}"
        title="Rename">
        <img src="/images/edit.png" alt="Edit" class="editIcon">
    </button>

  <button
    class="exportSessionBtn"
    data-id="${session.id}"
    title="Move">
    <img src="images/ExprtToDataBank.png" class="exportIcon" alt="Move">
</button>

    <button
        class="deleteSessionBtn"
        data-id="${session.id}"
        title="Delete">
        <img src="/images/delete.png" alt="Delete" class="deleteIcon">
    </button>

</div>
`;

        div.addEventListener("click", e => {

            if (
                e.target.closest(".deleteSessionBtn") ||
                e.target.closest(".editSessionBtn")
            ) {
                return;
            }



            currentSessionId = session.id;

            saveSessions();

            renderSessions();
            renderChat();
        });

        const deleteBtn = div.querySelector(".deleteSessionBtn");

        deleteBtn.addEventListener("click", e => {

            e.stopPropagation();

            deleteBtn.addEventListener("click", (e) => {

                e.stopPropagation();

                showDeleteSessionConfirmation(session.id);

            });
        });

        const exportBtn = div.querySelector(".exportSessionBtn");

        exportBtn.addEventListener("click", (e) => {

            e.stopPropagation();

            showExportSessionConfirmation(session.id);

        });








        // =====================================================
        // DELETE SESSION CONFIRMATION
        // =====================================================

        const deleteSessionConfirmModal =
            document.getElementById("deleteSessionConfirmModal");

        const confirmDeleteSessionBtn =
            document.getElementById("confirmDeleteSessionBtn");

        const cancelDeleteSessionBtn =
            document.getElementById("cancelDeleteSessionBtn");

        let pendingDeleteSessionId = null;


        // Show popup
        function showDeleteSessionConfirmation(sessionId) {

            pendingDeleteSessionId = sessionId;

            deleteSessionConfirmModal.classList.remove("hidden");
        }


        // Close popup
        function closeDeleteSessionConfirmation() {

            pendingDeleteSessionId = null;

            deleteSessionConfirmModal.classList.add("hidden");
        }


        // Cancel
        cancelDeleteSessionBtn?.addEventListener("click", () => {

            closeDeleteSessionConfirmation();

        });


        // Confirm Delete
        confirmDeleteSessionBtn?.addEventListener("click", async () => {

            if (!pendingDeleteSessionId) {
                closeDeleteSessionConfirmation();
                return;
            }

            const sessionId = pendingDeleteSessionId;

            closeDeleteSessionConfirmation();

            await deleteSession(sessionId);

        });



        const editBtn = div.querySelector(".editSessionBtn");

        editBtn.addEventListener("click", (e) => {
            e.stopPropagation();

            const titleElement = div.querySelector(".sessionTitle");

            const wrapper = document.createElement("div");
            wrapper.className = "sessionTitleEditor";

            const input = document.createElement("input");
            input.type = "text";
            input.value = session.title;
            input.className = "sessionTitleInput";

            wrapper.appendChild(input);

            const dateElement = div.querySelector(".sessionDate");

            div.querySelector(".sessionText").insertBefore(wrapper, dateElement);
            titleElement.remove();

            input.focus();
            input.select();

            input.addEventListener("click", (e) => e.stopPropagation());
            input.addEventListener("mousedown", (e) => e.stopPropagation());

            input.classList.add("editing");

            async function saveTitle() {

                input.classList.remove("editing");

                const newTitle = input.value.trim();

                session.title = newTitle || "Untitled Chat";

                if (!incognitoMode && !session.isIncognito) {
                    try {
                        await fetch(`/api/chat/session/${encodeURIComponent(session.id)}`, {
                            method: "PUT",
                            headers: {
                                "Content-Type": "application/json"
                            },
                            body: JSON.stringify({
                                title: session.title
                            })
                        });
                    }
                    catch (error) {
                        console.error("Failed to rename session", error);
                    }
                }

                renderSessions();
            }

            input.addEventListener("blur", saveTitle);

            input.addEventListener("keydown", (e) => {

                if (e.key === "Enter")
                    input.blur();

                if (e.key === "Escape") {
                    input.classList.remove("editing");
                    renderSessions();
                }

            });

        });

        sessionList.appendChild(div);

    });

 updateSidebarExpander();

}



function updateSidebarExpander() {
    const sessionList = document.getElementById("sessionList");
    const expander = document.getElementById("sidebarExpander");

    if (!sessionList || !expander) return;

    const hasScrollbar =
        sessionList.scrollHeight > sessionList.clientHeight;

    if (hasScrollbar) {
        // Move -10px to the right
        expander.style.transform =
            "translate(-10px, -50%)";
    } else {
        // Normal position
        expander.style.transform =
            "translateY(-50%)";
    }
}


// =====================================================
// TOAST NOTIFICATION
// =====================================================

function showSessionNotification(message, isError = false) {
    const toast = document.createElement("div");

    toast.className =
        `fileRepo-toast ${isError
            ? 'fileRepo-toast-error'
            : 'fileRepo-toast-success'}`;

    const iconName = isError ? 'close' : 'check';
    const iconBg = isError ? '#e5484d' : '#10b981';
    const barBg = isError ? '#e5484d' : '#10b981';

    toast.innerHTML = `
        <div style="display:flex;align-items:center;gap:12px;">
            <div style="
                width:30px;
                height:30px;
                border-radius:50%;
                background-color:${iconBg};
                display:flex;
                align-items:center;
                justify-content:center;
                flex-shrink:0;
            ">
                <i class="material-icons"
                   style="font-size:18px;color:#ffffff;">
                    ${iconName}
                </i>
            </div>

            <div style="
                display:flex;
                flex-direction:column;
                gap:6px;
                flex:1;
            ">
                <span style="
                    color:#1e293b;
                    font-size:14px;
                    font-weight:500;
                    line-height:1.4;
                ">
                    ${message}
                </span>

                <div style="
                    width:100%;
                    height:3px;
                    background-color:#e2e8f0;
                    border-radius:2px;
                    overflow:hidden;
                ">
                    <div class="fileRepo-toast-bar"
                         style="
                            width:100%;
                            height:100%;
                            background-color:${barBg};
                            transition:width 3s linear;
                         ">
                    </div>
                </div>
            </div>
        </div>
    `;

    document.body.appendChild(toast);

    setTimeout(() => {
        toast.classList.add("fileRepo-toast-show");

        const bar =
            toast.querySelector(".fileRepo-toast-bar");

        if (bar) {
            bar.style.width = "0%";
        }
    }, 20);

    setTimeout(() => {
        toast.classList.remove("fileRepo-toast-show");

        setTimeout(() => {
            toast.remove();
        }, 300);
    }, 3000);
}




// -----------------------------------------------------
// CHAT UI
// -----------------------------------------------------

const MODEL_COLORS = {
    "Llama-3.2": "#cc641f",
    "tinyllama-1.1": "#5D87B3",
    "llama-3.8": "#8B74B8",
    "Qwen3": "#5E9A7A"
};

function getModelColor(modelName) {

    const name =
        displayModelName(modelName)
            .toLowerCase();

    if (name.includes("llama-3.2"))
        return "#cc641f";

    if (name.includes("tinyllama-1.1"))
        return "#5D87B3";

    if (name.includes("llama-3.8"))
        return "#8B74B8";

    if (name.includes("qwen"))
        return "#5E9A7A";

    return "#475569";
}



function renderChat() {

    messagesContainer.innerHTML = "";

    const session =
        getCurrentSession();

    updateComposerPosition();

    if (!session) {
        return;
    }

    //hide session title 
    // chatTitle.textContent =
    //     session.title;


    if (
        !session.messages.length
    ) {

        emptyState.style.display =
            "block";

        messagesContainer.appendChild(
            emptyState
        );

        return;
    }

    emptyState.style.display =
        "none";

    session.messages.forEach(
        message => {

            console.log("Loaded message:", message);

            // Handle comparison mode (multiple responses)
            if (message.responses &&
                Array.isArray(message.responses) &&
                message.responses.length > 0) {

                renderComparisonMessageFromStorage(
                    message.question,
                    message.responses,
                    message.timestamp,
                    message.documents || [],
                    message.images || []
                );
            }
            // Handle single response mode
            else {
                renderMessage(
                    message.question,
                    message.answer,
                    message.model,
                    message.timestamp,
                    message.documents || [],
                    message.images || []
                );
            }
        }
    );

    scrollToBottom();
}



function renderUserAttachments(documents = [], images = [], container) {

    const row = document.createElement("div");
    row.className = "userAttachmentsContainer";

    function createAttachmentChip(file, type) {

        const chip = document.createElement("div");

        chip.className = "attachmentChip";
        chip.title = "Click to download";
        chip.style.cursor = "pointer";

        const icon = type === "image" ? "🖼️" : "📄";

        chip.innerHTML = `
            <span>${icon}</span>
            <span>${escapeHtml(file.fileName || "Attachment")}</span>
        `;

        chip.addEventListener("click", () => {

            if (!file.id) {
                console.error("Attachment ID is missing:", file);
                return;
            }

            const endpoint =
                type === "image"
                    ? `/api/images/${file.id}/download`
                    : `/api/documents/${file.id}/download`;

            const link = document.createElement("a");
            link.href = endpoint;
            link.download = file.fileName || "attachment";
            document.body.appendChild(link);
            link.click();
            link.remove();
        });

        return chip;
    }

    documents.forEach(doc => {
        row.appendChild(
            createAttachmentChip(doc, "document")
        );
    });

    images.forEach(img => {
        row.appendChild(
            createAttachmentChip(img, "image")
        );
    });

    if (row.children.length > 0) {
        container.appendChild(row);
    }
}


function renderMessage(
    question,
    answer,
    modelName,
    timestamp,
    documents = [],
    images = []
) {

    const user =
        document.createElement(
            "div"
        );

    user.className =
        "userBubble";

    const formattedTime =
        formatMessageTimestamp(timestamp);

    const cleanQuestion = question
        .replace(/^<p>/i, "")
        .replace(/<\/p>$/i, "")
        .replace(/<p>/gi, "")
        .replace(/<\/p>/gi, "<br>")
        .replace(/(<br\s*\/?>)+$/i, "");


    let attachments = "";

    user.innerHTML = `${cleanQuestion}<div class="messageTimestamp">Asked ${displayModelName(modelName)} | ${formattedTime}</div>`;

    renderUserAttachments(documents, images, user);

    messagesContainer.appendChild(
        user
    );

    const card =
        document.createElement(
            "div"
        );

    card.className =
        "aiCard";

    card.innerHTML = `
<div class="aiHeader aiHeaderRow"
     style="background:${getModelColor(modelName)}">

    <div class="headerLeft">
        <span class="modelTitle">
            ${escapeHtml(modelName || "Assistant")}
        </span>

        <span class="aiCardTimestamp">
            Responded on ${formattedTime}
        </span>
    </div>

    <button class="expandResponseBtn">
        <img src="/images/ExpandSinglePopup.png"
             class="w-4 h-4"
             title="Full screen">
    </button>

</div>

<div class="aiBody">
    ${answer ? escapeHtml(answer) : '<img src="/images/loading.gif" class="loadingGif">'}
</div>
`;

    messagesContainer.appendChild(
        card
    );

    const body = card.querySelector(".aiBody");
    body.classList.add("loading");

    return body;
}

function renderComparisonMessageFromStorage(
    question,
    responses,
    timestamp,
    documents = [],
    images = []
) {

    const user =
        document.createElement("div");

    user.className =
        "userBubble";

    const formattedTime =
        formatMessageTimestamp(timestamp);

    const cleanQuestion = question
        .replace(/^<p>/i, "")
        .replace(/<\/p>$/i, "")
        .replace(/<p>/gi, "")
        .replace(/<\/p>/gi, "<br>")
        .replace(/(<br\s*\/?>)+$/i, "");


    const modelNames = responses
        .map(r => displayModelName(r.model))
        .join(" & ");

    user.innerHTML = `${cleanQuestion}<div class="messageTimestamp">Asked ${modelNames} | ${formattedTime}</div>`;

    renderUserAttachments(documents, images, user);

    messagesContainer.appendChild(
        user
    );

    const wrapper =
        document.createElement("div");

    wrapper.className =
        "comparisonWrapper";

    wrapper.innerHTML = `
<div class="comparisonCards">

    <div class="aiCard">
       <div class="aiHeader aiHeaderRow modelA">

    <div class="headerLeft">
        <span class="modelATitle"></span>

        <span class="aiCardTimestamp">
            Responded on ${formattedTime}
        </span>
    </div>

    <div class="headerButtons">
        <button class="splitExpandBtn">
            <img src="/images/ExpandTwoPopups.png"
                 alt="Split Expander"
                 title="Expand Side by Side"
                 class="w-8 h-4 mr-1.5">
        </button>

        <button class="expandResponseBtn">
            <img src="/images/ExpandSinglePopup.png"
                 alt="Full Screen"
                 title="Full screen"
                 class="w-4 h-4">
        </button>
    </div>

</div>

        <div class="aiBody modelAContent">
        </div>
    </div>

    <div class="aiCard">
    <div class="aiHeader aiHeaderRow modelB">

    <div class="headerLeft">
        <span class="modelBTitle"></span>

        <span class="aiCardTimestamp">
            Responded on ${formattedTime}
        </span>
    </div>

    <div class="headerButtons">
            <button class="splitExpandBtn">
                <img src="/images/ExpandTwoPopups.png"
                     alt="Split Expander"
                     title="Expand Side by Side"
                     class="w-8 h-4 mr-1.5">
            </button>

            <button class="expandResponseBtn">
                <img src="/images/ExpandSinglePopup.png"
                     alt="Expander"
                     title="Full screen"
                     class="w-4 h-4">
            </button>
        </div>

    </div>

    <div class="aiBody modelBContent">
    </div>
</div>

</div>
`;

    messagesContainer.appendChild(
        wrapper
    );

    const modelAContent =
        wrapper.querySelector(
            ".modelAContent"
        );

    const modelBContent =
        wrapper.querySelector(
            ".modelBContent"
        );

    const modelAHeader =
        wrapper.querySelector(".modelA");

    const modelBHeader =
        wrapper.querySelector(".modelB");

    const modelATitle =
        wrapper.querySelector(".modelATitle");

    const modelBTitle =
        wrapper.querySelector(".modelBTitle");

    if (responses[0]) {

        modelATitle.textContent =
            responses[0].model || "Model A";

        modelAHeader.style.backgroundColor =
            getModelColor(responses[0].model);

        modelAHeader.style.color =
            "white";

        modelAContent.textContent =
            responses[0].answer || "";
    }

    if (responses[1]) {

        modelBTitle.textContent =
            responses[1].model || "Model B";

        modelBHeader.style.backgroundColor =
            getModelColor(responses[1].model);

        modelBHeader.style.color =
            "white";

        modelBContent.textContent =
            responses[1].answer || "";
    }

    return wrapper;
}

function renderComparisonMessage(
    question,
    timestamp,
    documents = [],
    images = []
) {

    const user =
        document.createElement("div");

    user.className =
        "userBubble";



    const formattedTime =
        formatMessageTimestamp(timestamp);

    const cleanQuestion = question
        .replace(/^<p>/i, "")
        .replace(/<\/p>$/i, "")
        .replace(/<p>/gi, "")
        .replace(/<\/p>/gi, "<br>")
        .replace(/(<br\s*\/?>)+$/i, "");


    const modelNames = selectedModels
        .map(model => displayModelName(model))
        .join(" & ");

    user.innerHTML = `${cleanQuestion}<div class="messageTimestamp">Asked ${modelNames} | ${formattedTime}</div>`;

    renderUserAttachments(documents, images, user);

    messagesContainer.appendChild(
        user
    );

    const wrapper =
        document.createElement("div");

    wrapper.className =
        "comparisonWrapper";



    wrapper.innerHTML = `
<div class="comparisonStatus">
    Generating responses...
</div>

<div class="comparisonCards">

    <div class="aiCard">
      <div class="aiHeader aiHeaderRow modelA">

    <div class="headerLeft">
        <span class="modelATitle"></span>

        <span class="aiCardTimestamp">
            Responded on ${formattedTime}
        </span>
    </div>

    <div class="headerButtons">
        <button class="splitExpandBtn">
            <img src="/images/ExpandTwoPopups.png"
                 alt="Split Expander"
                 title="Expand Side by Side"
                 class="w-8 h-4 mr-1.5">
        </button>

        <button class="expandResponseBtn">
            <img src="/images/ExpandSinglePopup.png"
                 alt="Expander"
                 title="Full screen"
                 class="w-4 h-4">
        </button>
    </div>


</div>

       <div class="aiBody modelAContent">
    <img src="/images/loading.gif" class="loadingGif">
</div>
    </div>

    <div class="aiCard">
        <div class="aiHeader aiHeaderRow modelB">
  

    <div class="headerLeft">
        <span class="modelBTitle"></span>

        <span class="aiCardTimestamp">
            Responded on ${formattedTime}
        </span>
    </div>

    <div class="headerButtons">
        <button class="splitExpandBtn">
            <img src="/images/ExpandTwoPopups.png"
                 alt="Split Expander"
                 title="Expand Side by Side"
                 class="w-8 h-4 mr-1.5">
        </button>

        <button class="expandResponseBtn">
            <img src="/images/ExpandSinglePopup.png"
                 alt="Expander"
                 title="Full screen"
                 class="w-4 h-4">
        </button>
    </div>
</div>

     <div class="aiBody modelBContent">
    <img src="/images/loading.gif" class="loadingGif">
</div>
    </div>

</div>
`;

    messagesContainer.appendChild(
        wrapper
    );

    return {

        wrapper,

        status:
            wrapper.querySelector(
                ".comparisonStatus"
            ),

        cards:
            wrapper.querySelector(
                ".comparisonCards"
            ),

        modelA:
            wrapper.querySelector(
                ".modelAContent"
            ),

        modelB:
            wrapper.querySelector(
                ".modelBContent"
            ),

        modelAHeader:
            wrapper.querySelector(
                ".modelA"
            ),

        modelBHeader:
            wrapper.querySelector(
                ".modelB"
            )
    };
}




function scrollToBottom() {

    messagesContainer.scrollTop =
        messagesContainer.scrollHeight;
}




messagesContainer.addEventListener("click", async e => {

    const button =
        e.target.closest(".removeAttachment");

    if (!button)
        return;

    const id =
        button.dataset.id;

    const type =
        button.dataset.type;

    const url =
        type === "document"
            ? `/api/documents/${id}`
            : `/api/images/${id}`;

    const response =
        await fetch(url, {

            method: "DELETE"

        });

    if (!response.ok) {

        alert("Delete failed.");

        return;

    }

    button.closest(".attachmentChip").remove();

});



// -----------------------------------------------------
// UTILITIES
// -----------------------------------------------------

function escapeHtml(text) {

    const div =
        document.createElement(
            "div"
        );

    div.textContent =
        text;

    return div.innerHTML;
}

// =====================================================
// SAVE SESSION TO VAULT MODAL LOGIC
// =====================================================

let vaultModalSessionId = null;
let vaultModalSelectedFolderId = 0;
let vaultModalSelectedFolderName = '';
let vaultModalItems = [];
let vaultModalRootItem = null;
let vaultModalSearchTerm = '';

function updateVaultModalBreadcrumb() {
    const titleEl = document.getElementById("vaultExportSessionTitle");
    const pathEl = document.getElementById("vaultExportSelectedPath");
    if (!pathEl) return;
    const title = (titleEl ? (titleEl.textContent || titleEl.value || "") : "").trim() || "Untitled";
    let fullPath = "";
    if (vaultModalSelectedFolderId && vaultModalSelectedFolderName) {
        fullPath = `Sessions / ${vaultModalSelectedFolderName} / ${title}`;
    } else {
        fullPath = `Sessions / ${title}`;
    }
    pathEl.textContent = fullPath;
    pathEl.title = fullPath;
}

async function loadVaultModalData() {
    const tbody = document.getElementById("vaultExportTableBody");
    if (!tbody) return;

    tbody.innerHTML = `<tr><td colspan="6" class="text-center py-6 text-slate-400">Loading Session Vault folders...</td></tr>`;

    try {
        const res = await fetch("/api/databank/items");
        if (!res.ok) throw new Error("Failed to load Data Bank items");
        vaultModalItems = await res.json();
    } catch (e) {
        console.error("Error fetching databank items for vault export:", e);
        tbody.innerHTML = `<tr><td colspan="6" class="text-center py-6 text-rose-500">Failed to load folders.</td></tr>`;
        return;
    }

    // Find Root item
    vaultModalRootItem = vaultModalItems.find(x => x.parentId === 0 && (x.name === "Sessions" || x.name === "Root") && x.type === "Folder");
    if (!vaultModalRootItem) {
        vaultModalRootItem = { id: 0, name: "Sessions", type: "Folder", parentId: 0, myRef: "", attachedBy: "System", attachedOn: "" };
    }

    // Auto-select first child folder if none currently selected
    const rootId = vaultModalRootItem.id;
    const childFolders = vaultModalItems.filter(x => x.parentId === rootId && x.type === "Folder");
    childFolders.sort((a, b) => (b.id || 0) - (a.id || 0));
    if ((!vaultModalSelectedFolderId || vaultModalSelectedFolderId === rootId) && childFolders.length > 0) {
        vaultModalSelectedFolderId = childFolders[0].id;
        vaultModalSelectedFolderName = childFolders[0].name;
    }

    updateVaultModalBreadcrumb();
    renderVaultModalTable();
}

function renderVaultModalTable() {
    const tbody = document.getElementById("vaultExportTableBody");
    if (!tbody || !vaultModalRootItem) return;

    const rootId = vaultModalRootItem.id;
    const childFolders = vaultModalItems.filter(x => x.parentId === rootId && x.type === "Folder");
    childFolders.sort((a, b) => (b.id || 0) - (a.id || 0));

    // Calculate recursive sizes for child folders
    function calculateFolderSize(folderId) {
        let size = 0;
        for (const item of vaultModalItems) {
            if (item.parentId === folderId) {
                if (item.type === "Folder") {
                    size += calculateFolderSize(item.id);
                } else if (item.fileSize) {
                    const parsed = parseInt(item.fileSize, 10);
                    if (!isNaN(parsed)) size += parsed;
                }
            }
        }
        return size;
    }

    // Calculate total root size
    let totalRootSize = 0;
    for (const item of vaultModalItems) {
        if (item.type !== "Folder" && item.fileSize) {
            const parsed = parseInt(item.fileSize, 10);
            if (!isNaN(parsed)) totalRootSize += parsed;
        }
    }

    // Apply search filter (match ANY argument separated by ++)
    const terms = vaultModalSearchTerm.split("++").map(t => t.trim().toLowerCase()).filter(Boolean);
    const filteredFolders = childFolders.filter(folder => {
        if (terms.length === 0) return true;
        const name = (folder.name || "").toLowerCase();
        const desc = (folder.myRef || "").toLowerCase();
        const creator = (folder.attachedBy || "").toLowerCase();
        return terms.some(term => name.includes(term) || desc.includes(term) || creator.includes(term));
    });

    let html = "";

    const rootColor = (typeof getLevelColor === "function") ? getLevelColor(0) : '#475569';
    const rootBoxIcon = (typeof fileRepoGetBoxIcon === "function") ? fileRepoGetBoxIcon('Folder', 0) : `
        <div style="width:28px;height:28px;border-radius:6px;background-color:#e2e8f0;display:inline-flex;align-items:center;justify-content:center;flex-shrink:0;margin-right:8px;">
            <i class="material-icons" style="font-size:17px;color:#475569;">folder_open</i>
        </div>
    `;

    // 1. Root "Sessions" Row (NOT selectable as destination - cannot store sessions directly in root)
    html += `
        <tr class="vault-root-row cursor-default hover:bg-slate-50 transition-colors" data-folder-id="${rootId}">
            <td>
                <div class="fileRepo-titleCell fileRepo-indent0" style="display:flex;align-items:center;gap:4px;">
                    <span style="display:inline-flex;align-items:center;justify-content:center;width:18px;height:18px;color:${rootColor};">
                        <i class="material-icons" style="font-size:18px;color:${rootColor};">keyboard_arrow_down</i>
                    </span>
                    ${rootBoxIcon}
                    <span style="font-weight:500;color:#1e293b;">${escapeHtml(vaultModalRootItem.name)}</span>
                </div>
            </td>
            <td><span style="font-weight:600;color:${rootColor};">Folder</span></td>
            <td><span style="font-weight:600;color:${rootColor};">${typeof formatFileSize === "function" ? formatFileSize(totalRootSize) : totalRootSize}</span></td>
            <td><span style="color:#475569;">-</span></td>
            <td><span style="color:#475569;">${escapeHtml(vaultModalRootItem.attachedBy || "System")}</span></td>
            <td><span style="color:#475569;">-</span></td>
        </tr>
    `;

    // 2. Action row: "+ Create New Folder" directly under Sessions
    html += `
        <tr class="hover:bg-blue-50/50 cursor-pointer">
            <td colspan="6" style="padding: 8px 14px; border-right: none;" id="vaultOpenCreateFolderBtn">
                <div class="flex items-center gap-2 cursor-pointer text-[#1544a4] hover:text-[#0c2b64] font-medium text-xs" style="padding-left: 28px;">
                    <i class="material-icons text-[#1544a4]" style="font-size: 19px;">add_circle</i>
                    <span style="color:#1544a4;font-weight:500;font-size:12px;">Create New Folder</span>
                </div>
            </td>
        </tr>
    `;

    // 3. Child folder rows
    filteredFolders.forEach(folder => {
        const folderSize = calculateFolderSize(folder.id);
        const isSelected = (vaultModalSelectedFolderId === folder.id);
        const folderColor = (typeof getLevelColor === "function") ? getLevelColor(1) : '#b517e0';
        const folderBoxIcon = (typeof fileRepoGetBoxIcon === "function") ? fileRepoGetBoxIcon('Folder', 1) : `
            <div style="width:28px;height:28px;border-radius:6px;background-color:#f3e8ff;display:inline-flex;align-items:center;justify-content:center;flex-shrink:0;margin-right:8px;">
                <i class="material-icons" style="font-size:17px;color:#b517e0;">folder_open</i>
            </div>
        `;

        html += `
            <tr class="vault-folder-row cursor-pointer hover:bg-slate-50 transition-colors ${isSelected ? 'vault-radio-selected' : ''}" data-folder-id="${folder.id}" data-folder-name="${escapeHtml(folder.name)}">
                <td>
                    <div class="fileRepo-titleCell" style="padding-left: 28px; display:flex; align-items:center; gap:4px;">
                        <span class="vault-radio-circle">
                            <span class="vault-radio-dot"></span>
                        </span>
                        ${folderBoxIcon}
                        <span style="font-weight:500;color:#1e293b;">${escapeHtml(folder.name)}</span>
                    </div>
                </td>
                <td><span style="font-weight:600;color:${folderColor};">Folder</span></td>
                <td><span style="font-weight:600;color:${folderColor};">${typeof formatFileSize === "function" ? formatFileSize(folderSize) : folderSize}</span></td>
                <td><span style="color:#475569;" class="truncate block max-w-[200px]" title="${escapeHtml(folder.myRef || '')}">${escapeHtml(folder.myRef || '')}</span></td>
                <td><span style="color:#475569;">${escapeHtml(folder.attachedBy || '')}</span></td>
                <td><span style="color:#475569;">${escapeHtml(folder.attachedOn || '')}</span></td>
            </tr>
        `;
    });

    // Filler row to ensure vertical borders stretch full height to the bottom
    html += `
        <tr class="vault-filler-row">
            <td></td>
            <td></td>
            <td></td>
            <td></td>
            <td></td>
            <td></td>
        </tr>
    `;

    tbody.innerHTML = html;

    // Attach row click listeners ONLY to child folders (Sessions root is not selectable)
    tbody.querySelectorAll(".vault-folder-row").forEach(row => {
        row.addEventListener("click", () => {
            const fId = parseInt(row.getAttribute("data-folder-id"), 10);
            const fName = row.getAttribute("data-folder-name") || "";
            vaultModalSelectedFolderId = fId;
            vaultModalSelectedFolderName = fName;
            tbody.querySelectorAll(".vault-folder-row").forEach(r => r.classList.remove("vault-radio-selected"));
            row.classList.add("vault-radio-selected");
            updateVaultModalBreadcrumb();
        });
    });

    // Attach open create folder submodal button
    document.getElementById("vaultOpenCreateFolderBtn")?.addEventListener("click", (e) => {
        e.stopPropagation();
        openVaultCreateFolderSubmodal();
    });
}

function openVaultCreateFolderSubmodal() {
    const subModal = document.getElementById("vaultCreateFolderSubModal");
    const nameInput = document.getElementById("vaultNewFolderName");
    const descInput = document.getElementById("vaultNewFolderDesc");
    const createBtn = document.getElementById("vaultOpenCreateFolderBtn");
    const modalDialog = document.getElementById("exportSessionConfirmModal")?.querySelector(".relative") || document.getElementById("exportSessionConfirmModal")?.firstElementChild;

    if (!subModal) return;
    if (nameInput) nameInput.value = "";
    if (descInput) descInput.value = "";

    subModal.classList.remove("hidden");

    if (createBtn && modalDialog) {
        const btnRect = createBtn.getBoundingClientRect();
        const dialogRect = modalDialog.getBoundingClientRect();

        const topOffset = Math.round(btnRect.bottom - dialogRect.top + 6);
        const leftOffset = Math.max(20, Math.round(btnRect.left - dialogRect.left));

        subModal.style.position = "absolute";
        subModal.style.top = `${topOffset}px`;
        subModal.style.left = `${leftOffset}px`;
        subModal.style.zIndex = "10010";
    }

    nameInput?.focus();
}

function closeVaultCreateFolderSubmodal() {
    const subModal = document.getElementById("vaultCreateFolderSubModal");
    if (subModal) subModal.classList.add("hidden");
}

function setVaultDescErrorState(hasError) {
    const descInput = document.getElementById("vaultExportSessionDesc");
    const descError = document.getElementById("vaultExportDescError");
    if (!descInput) return;

    if (hasError) {
        descInput.classList.add("vault-input-error");
        descInput.classList.remove("border-slate-300", "focus:border-blue-500", "focus:ring-blue-500");
        descInput.classList.add("border-red-500", "focus:border-red-500", "focus:ring-red-500");
        if (descError) {
            descError.classList.remove("hidden");
        }
    } else {
        descInput.classList.remove("vault-input-error");
        descInput.classList.remove("border-red-500", "focus:border-red-500", "focus:ring-red-500");
        descInput.classList.add("border-slate-300", "focus:border-blue-500", "focus:ring-blue-500");
        if (descError) {
            descError.classList.add("hidden");
        }
    }
}

function showExportSessionConfirmation(sessionId) {
    vaultModalSessionId = sessionId;
    vaultModalSelectedFolderId = 0;
    vaultModalSelectedFolderName = "";
    vaultModalSearchTerm = "";

    const session = (typeof sessions !== "undefined" && Array.isArray(sessions)) ? sessions.find(s => s.id === sessionId) : null;
    const titleEl = document.getElementById("vaultExportSessionTitle");
    const descInput = document.getElementById("vaultExportSessionDesc");
    const searchInput = document.getElementById("vaultExportSearch");
    const modal = document.getElementById("exportSessionConfirmModal");

    const sessionTitle = session ? (session.title || "Untitled Session") : "Untitled Session";
    if (titleEl) {
        titleEl.textContent = sessionTitle;
        titleEl.title = sessionTitle;
    }
    if (descInput) {
        descInput.value = "";
    }
    setVaultDescErrorState(false);
    if (searchInput) {
        searchInput.value = "";
    }

    closeVaultCreateFolderSubmodal();
    updateVaultModalBreadcrumb();

    if (modal) {
        modal.classList.remove("hidden");
    }

    loadVaultModalData();
}

function closeExportSessionConfirmation() {
    vaultModalSessionId = null;
    const modal = document.getElementById("exportSessionConfirmModal");
    if (modal) {
        modal.classList.add("hidden");
    }
    setVaultDescErrorState(false);
    closeVaultCreateFolderSubmodal();
}

async function exportSessionById(sessionId, targetFolderId, title, description) {
    const session = (typeof sessions !== "undefined" && Array.isArray(sessions)) ? sessions.find(s => s.id === sessionId) : null;

    if (!session) {
        alert("Session not found.");
        return;
    }

    if (session.isIncognito) {
        alert("Incognito sessions cannot be exported.");
        return;
    }

    const confirmBtn = document.getElementById("confirmExportSessionBtn");

    try {
        if (confirmBtn) {
            confirmBtn.disabled = true;
            confirmBtn.textContent = "Saving...";
        }

        const response = await fetch(
            `/api/chat/session/${encodeURIComponent(sessionId)}/export`,
            {
                method: "POST",
                headers: { "Content-Type": "application/json" },
                body: JSON.stringify({
                    targetFolderId: targetFolderId || 0,
                    title: title || session.title,
                    description: description || ""
                })
            }
        );

        if (!response.ok) {
            const errorText = await response.text();
            throw new Error(errorText || "Failed to move session.");
        }

        const result = await response.json();

        if (result.success) {
            closeExportSessionConfirmation();
            showSessionNotification("Session moved successfully to Session Vault.");
            await loadSessions();
        } else {
            throw new Error(result.message || "Session export failed.");
        }
    } catch (error) {
        console.error("Session export failed:", error);
        showSessionNotification("Failed to move session.", true);
    } finally {
        if (confirmBtn) {
            confirmBtn.disabled = false;
            confirmBtn.textContent = "Save Session";
        }
    }
}

// Wire Save Session to Vault UI Events once DOM is ready or immediately
function initVaultExportModalEvents() {
    // Title input changes breadcrumb
    document.getElementById("vaultExportSessionTitle")?.addEventListener("input", () => {
        updateVaultModalBreadcrumb();
    });

    // Search input filters table
    document.getElementById("vaultExportSearch")?.addEventListener("input", (e) => {
        vaultModalSearchTerm = e.target.value;
        renderVaultModalTable();
    });

    // Description input events for validation and tooltip
    const descInput = document.getElementById("vaultExportSessionDesc");
    const descTooltip = document.getElementById("vaultExportDescTooltip");
    const descLabel = document.querySelector('label[for="vaultExportSessionDesc"]');

    if (descInput) {
        descInput.addEventListener("input", (e) => {
            const val = (e.target.value || "").trim();
            if (val.length > 0 && val.length < 3) {
                setVaultDescErrorState(true);
            } else {
                setVaultDescErrorState(false);
            }
        });

        descInput.addEventListener("blur", (e) => {
            const val = (e.target.value || "").trim();
            if (val.length > 0 && val.length < 3) {
                setVaultDescErrorState(true);
            } else {
                setVaultDescErrorState(false);
            }
        });
    }

    if (descTooltip && descLabel) {
        descLabel.addEventListener("mouseenter", () => descTooltip.classList.add("active"));
        descLabel.addEventListener("mouseleave", () => descTooltip.classList.remove("active"));
    }

    // Close & Cancel buttons
    document.getElementById("cancelExportSessionBtn")?.addEventListener("click", () => {
        closeExportSessionConfirmation();
    });

    document.getElementById("closeVaultExportModalBtn")?.addEventListener("click", () => {
        closeExportSessionConfirmation();
    });

    // Create New Folder Submodal buttons
    document.getElementById("cancelVaultNewFolderBtn")?.addEventListener("click", () => {
        closeVaultCreateFolderSubmodal();
    });

    document.getElementById("confirmVaultNewFolderBtn")?.addEventListener("click", async () => {
        const nameInput = document.getElementById("vaultNewFolderName");
        const descInput = document.getElementById("vaultNewFolderDesc");
        const btn = document.getElementById("confirmVaultNewFolderBtn");

        const name = (nameInput?.value || "").trim();
        const desc = (descInput?.value || "").trim();

        if (!name) {
            alert("Please enter a folder name.");
            nameInput?.focus();
            return;
        }

        if (btn) {
            btn.disabled = true;
            btn.style.opacity = "0.5";
            btn.style.cursor = "not-allowed";
        }

        try {
            const rootId = vaultModalRootItem ? vaultModalRootItem.id : 0;
            const res = await fetch("/api/databank/items", {
                method: "POST",
                headers: { "Content-Type": "application/json" },
                body: JSON.stringify({
                    name: name,
                    parentId: rootId,
                    type: "Folder",
                    myRef: desc
                })
            });

            if (!res.ok) {
                const err = await res.text();
                throw new Error(err || "Failed to create folder");
            }

            const createdFolder = await res.json();
            closeVaultCreateFolderSubmodal();

            // Refresh items and select the new folder
            await loadVaultModalData();
            if (createdFolder && createdFolder.id) {
                vaultModalSelectedFolderId = createdFolder.id;
                vaultModalSelectedFolderName = createdFolder.name;
                renderVaultModalTable();
                updateVaultModalBreadcrumb();
            }

            if (typeof showSessionNotification === "function") {
                showSessionNotification(`Folder "${name}" created successfully.`);
            }
        } catch (err) {
            console.error("Failed to create folder in vault:", err);
            alert(err.message || "Failed to create folder.");
        } finally {
            if (btn) {
                btn.disabled = false;
                btn.style.opacity = "";
                btn.style.cursor = "";
            }
        }
    });

    // Save Session button
    document.getElementById("confirmExportSessionBtn")?.addEventListener("click", async () => {
        if (!vaultModalSessionId) {
            closeExportSessionConfirmation();
            return;
        }

        const descInput = document.getElementById("vaultExportSessionDesc");
        const desc = (descInput?.value || "").trim();

        if (desc.length > 0 && desc.length < 3) {
            setVaultDescErrorState(true);
            descInput?.focus();
            return;
        }

        const rootId = vaultModalRootItem ? vaultModalRootItem.id : 0;
        if (!vaultModalSelectedFolderId || vaultModalSelectedFolderId === rootId) {
            const childFolders = (vaultModalItems || []).filter(x => x.parentId === rootId && x.type === "Folder");
            if (childFolders.length === 0) {
                alert("Cannot save directly in the root Sessions folder. Please create a folder first using '+ Create New Folder'.");
                openVaultCreateFolderSubmodal();
            } else {
                alert("Cannot save directly in the root Sessions folder. Please select a subfolder.");
            }
            return;
        }

        const sessionId = vaultModalSessionId;
        const titleEl = document.getElementById("vaultExportSessionTitle");
        const title = (titleEl ? (titleEl.textContent || titleEl.value || "") : "").trim();
        const targetFolderId = vaultModalSelectedFolderId;

        await exportSessionById(sessionId, targetFolderId, title, desc);
    });
}

if (document.readyState === "loading") {
    document.addEventListener("DOMContentLoaded", initVaultExportModalEvents);
} else {
    initVaultExportModalEvents();
}

// -----------------------------------------------------
// EVENTS
// -----------------------------------------------------

newSessionBtn.addEventListener(
    "click",
    createSession
);

exportSessionBtn?.addEventListener(
    "click",
    async () => {
        if (!currentSessionId) {
            alert("Please select a session first.");
            return;
        }

        await exportSessionById(currentSessionId);
    }
);

searchInput.addEventListener(
    "input",
    renderSessions
);

clearChatsBtn.addEventListener(
    "click",
    async () => {



        if (
            !confirm(
                "Delete all sessions?"
            )
        ) {
            return;
        }

        try {
            for (const session of [...sessions]) {
                await fetch(`/api/chat/session/${encodeURIComponent(session.id)}`, {
                    method: "DELETE"
                });
            }
        }
        catch (error) {
            console.error("Failed to clear sessions", error);
        }

        sessions = [];
        currentSessionId = null;
        resetPendingAttachments();
        await createSession();
    }
);

// -----------------------------------------------------
// INIT
// -----------------------------------------------------

void loadSessions();

// =====================================================
// PART 2 - ENGINE CONTROLS
// =====================================================

const enginePathInput =
    document.getElementById(
        "enginePath"
    );

const modelPathInput =
    document.getElementById(
        "modelPath"
    );

const portInput =
    document.getElementById(
        "port"
    );

const contextSizeInput =
    document.getElementById(
        "contextSize"
    );

const gpuLayersInput =
    document.getElementById(
        "gpuLayers"
    );

const saveEngineButton =
    document.getElementById(
        "saveEngine"
    );

const startEngineButton =
    document.getElementById(
        "startEngine"
    );

const stopEngineButton =
    document.getElementById(
        "stopEngine"
    );

const refreshModelsButton =
    document.getElementById(
        "refreshModels"
    );

const modelSelect =
    document.getElementById(
        "model"
    );

const engineStatus =
    document.getElementById(
        "engineStatus"
    );

const modelUrlInput =
    document.getElementById(
        "modelUrl"
    );

const modelFileNameInput =
    document.getElementById(
        "modelFileName"
    );

const downloadModelButton =
    document.getElementById(
        "downloadModel"
    );

const downloadStatus =
    document.getElementById(
        "downloadStatus"
    );

const systemPrompt =
    document.getElementById(
        "systemPrompt"
    );

// =====================================================
// STATUS HELPERS
// =====================================================

function setEngineStatus(
    text,
    isError = false
) {

    engineStatus.textContent =
        text;

    engineStatus.style.color =
        isError
            ? "#dc2626"
            : "";
}

function setDownloadStatus(
    text,
    isError = false
) {

    downloadStatus.textContent =
        text;

    downloadStatus.style.color =
        isError
            ? "#dc2626"
            : "";
}

// =====================================================
// CONFIG
// =====================================================

function getConfigFromForm() {

    return {

        enginePath:
            enginePathInput.value.trim(),

        modelPath:
            modelPathInput.value.trim(),

        port:
            Number(
                portInput.value || 8080
            ),

        contextSize:
            Number(
                contextSizeInput.value
                || 4096
            ),

        gpuLayers:
            Number(
                gpuLayersInput.value
                || 0
            )
    };
}

async function loadConfig() {

    const response =
        await fetch(
            "/api/engine/config",
            {
                cache:
                    "no-store"
            }
        );

    const data =
        await response.json();

    const config =
        data.config;

    enginePathInput.value =
        config.enginePath || "";

    modelPathInput.value =
        config.modelPath || "";

    portInput.value =
        config.port || 8080;

    contextSizeInput.value =
        config.contextSize || 4096;

    gpuLayersInput.value =
        config.gpuLayers || 0;

    if (
        data.status?.running
    ) {

        setEngineStatus(
            `Engine running on ${data.status.endpoint}`
        );
    }
    else {

        setEngineStatus(
            "Engine stopped"
        );
    }

    if (
        config.modelPath
    ) {

        // activeModel.textContent =
        //     fileName(
        //         config.modelPath
        //     );
    }
}

async function saveConfig() {

    const response =
        await fetch(
            "/api/engine/config",
            {
                method: "POST",
                headers: {
                    "Content-Type":
                        "application/json"
                },
                body:
                    JSON.stringify(
                        getConfigFromForm()
                    )
            }
        );

    const data =
        await response.json();

    if (
        !response.ok
    ) {

        throw new Error(
            data.error ||
            "Failed to save config."
        );
    }

    setEngineStatus(
        "Configuration saved."
    );
}

// =====================================================
// ENGINE
// =====================================================

async function startEngine() {

    await saveConfig();

    setEngineStatus(
        "Starting engine..."
    );

    const response =
        await fetch(
            "/api/engine/start",
            {
                method: "POST"
            }
        );

    const data =
        await response.json();

    if (
        !response.ok
    ) {

        throw new Error(
            data.error ||
            "Failed to start engine."
        );
    }

    setEngineStatus(
        data.message ||
        "Engine started."
    );
}

async function stopEngine() {

    const response =
        await fetch(
            "/api/engine/stop",
            {
                method: "POST"
            }
        );

    const data =
        await response.json();

    if (
        !response.ok
    ) {

        throw new Error(
            data.error ||
            "Failed to stop engine."
        );
    }

    setEngineStatus(
        "Engine stopped."
    );
}

// =====================================================
// MODEL LOADING
// =====================================================

async function loadModels() {

    modelSelect.innerHTML = "";

    try {

        const response =
            await fetch(
                "/api/models",
                {
                    cache:
                        "no-store"
                }
            );

        const data =
            await response.json();

        if (
            !response.ok
        ) {

            throw new Error(
                data.error ||
                "Failed to load models."
            );
        }

        availableModels = data.models || [];
        loadSelectedModels();

        // // initialize only once
        // if (!selectedModels[0] && availableModels.length > 0)
        //     selectedModels[0] = availableModels[0].path;

        // if (!selectedModels[1] && availableModels.length > 1)
        //     selectedModels[1] = availableModels[1].path;

        // modelSelect.append(
        //     new Option("Select Model", "")
        // );


        // const noneButton = document.createElement("button");

        // noneButton.className =
        //     "w-full px-4 py-2 text-left hover:bg-slate-100";

        // noneButton.textContent = "None";

        // if (selectedModels[slot] === null) {
        //     noneButton.innerHTML = `<span>None ✓</span>`;
        //     noneButton.disabled = true;
        //     noneButton.classList.add(
        //         "opacity-70",
        //         "cursor-default"
        //     );
        // } else {
        //     noneButton.onclick = () => {
        //         selectedModels[slot] = null;
        //         renderModelSlots();
        //         updateModelSelectionState();
        //     };
        // }

        // menu.appendChild(noneButton);

        availableModels.forEach(model => {

            modelSelect.append(
                new Option(model.name, model.path)
            );

        });

        renderModelSlots();

        setEngineStatus(
            `${availableModels.length} model(s) found`
        );
    }
    catch (err) {

        setEngineStatus(
            err.message,
            true
        );
    }
}

function updateModelSelectionState() {

    const noModelSelected =
        !selectedModels[0] &&
        !selectedModels[1];


    const editor =
        document.querySelector(
            ".note-editable"
        );


    if (editor) {

        editor.setAttribute(
            "contenteditable",
            noModelSelected
                ? "false"
                : "true"
        );

        editor.classList.toggle(
            "model-selection-required",
            noModelSelected
        );
    }


    if (sendButton) {

        sendButton.disabled =
            noModelSelected;

        sendButton.style.opacity =
            noModelSelected
                ? "0.4"
                : "1";

        sendButton.style.cursor =
            noModelSelected
                ? "not-allowed"
                : "pointer";
    }
}


function renderModelSlots() {

    modelSlots.innerHTML = "";

    for (let slot = 0; slot < 2; slot++) {

        const wrapper = document.createElement("div");

        wrapper.className = "relative";

        const button = document.createElement("button");

        button.className =
            "model-chip flex items-center gap-2 px-2";

        const selectedPath = selectedModels[slot];

        const selectedModel =
            availableModels.find(x => x.path === selectedPath);

        button.innerHTML =
            `
          ${selectedModel
                ? displayModelName(selectedModel.name)
                : "None"
            }
            </span>

            <span>▼</span>
            `;

        const menu =
            createModelDropdown(slot);

        button.onclick = e => {

            e.stopPropagation();

            document
                .querySelectorAll(".model-dropdown")
                .forEach(x => {

                    if (x !== menu)
                        x.classList.add("hidden");

                });

            menu.classList.toggle("hidden");

        };

        wrapper.appendChild(button);

        wrapper.appendChild(menu);

        modelSlots.appendChild(wrapper);
}

updateModelSelectionState();
updateVisionSupport();
}


function createModelDropdown(slot) {

    const menu =
        document.createElement("div");

    menu.className =
        "model-dropdown hidden absolute mt-2 w-56 bg-white border rounded-lg shadow-lg z-50";


    // =====================================================
    // NONE OPTION
    // =====================================================

    const noneButton =
        document.createElement("button");

    noneButton.type = "button";

    noneButton.className =
        "w-full px-4 py-2 text-left hover:bg-slate-100 flex justify-between";

    noneButton.innerHTML =
        selectedModels[slot] === null
            ? `<span>None ✓</span>`
            : `<span>None</span>`;


    noneButton.onclick = (e) => {

        e.stopPropagation();

       selectedModels[slot] = null;

saveSelectedModels();

menu.classList.add("hidden");

renderModelSlots();
updateModelSelectionState();
    };


    menu.appendChild(noneButton);


    // =====================================================
    // DIVIDER
    // =====================================================

    const divider =
        document.createElement("hr");

    divider.className = "my-1";

    menu.appendChild(divider);


    // =====================================================
    // MODELS
    // =====================================================

    availableModels.forEach(model => {

        const item =
            document.createElement("button");

        item.type = "button";

        item.className =
            "w-full px-4 py-2 text-left hover:bg-slate-100 flex justify-between";

        const other =
            selectedModels[
            slot === 0 ? 1 : 0
            ];


        // ---------------------------------------------
        // Current slot selected
        // ---------------------------------------------

        if (
            selectedModels[slot] ===
            model.path
        ) {

            item.innerHTML =
                `<span>
                    ${displayModelName(model.name)} ✓
                 </span>`;

            item.disabled = true;

            item.classList.add(
                "opacity-70",
                "cursor-default"
            );
        }


        // ---------------------------------------------
        // Selected in other slot
        // ---------------------------------------------

        else if (
            other === model.path
        ) {

            item.innerHTML =
                `<span>
                    ${displayModelName(model.name)}
                 </span>`;

            item.disabled = true;

            item.classList.add(
                "opacity-40",
                "cursor-not-allowed"
            );
        }


        // ---------------------------------------------
        // Available
        // ---------------------------------------------

        else {

            item.innerHTML =
                `<span>
                    ${displayModelName(model.name)}
                 </span>`;

            item.onclick = (e) => {

                e.stopPropagation();

selectedModels[slot] =
    model.path;

saveSelectedModels();

menu.classList.add("hidden");

renderModelSlots();
updateModelSelectionState();
            };
        }


        menu.appendChild(item);

    });


    // =====================================================
    // ADD NEW MODEL
    // =====================================================

    menu.appendChild(
        document.createElement("hr")
    );

    // const addButton =
    //     document.createElement("button");

    // addButton.type = "button";

    // addButton.className =
    //     "w-full text-left px-4 py-2 text-blue-600 hover:bg-blue-50";

    // // addButton.innerHTML =
    // //     "+ Add New Model";

    // addButton.onclick = (e) => {

    //     e.stopPropagation();

    //     menu.classList.add("hidden");

    //     document
    //         .getElementById("settingsPanel")
    //         ?.classList.remove("hidden");

    //     modelUrlInput.focus();
    // };

    // menu.appendChild(addButton);


    return menu;
}

document.addEventListener("click", () => {

    document
        .querySelectorAll(".model-dropdown")
        .forEach(x => x.classList.add("hidden"));

});

// =====================================================
// DOWNLOAD MODEL
// =====================================================

async function downloadModel() {

    const url =
        modelUrlInput.value.trim();

    const fileNameValue =
        modelFileNameInput.value.trim();

    if (!url) {

        setDownloadStatus(
            "Enter a model URL first.",
            true
        );

        return;
    }

    try {

        downloadModelButton.disabled =
            true;

        setDownloadStatus(
            "Downloading..."
        );

        const response =
            await fetch(
                "/api/models/download",
                {
                    method: "POST",
                    headers: {
                        "Content-Type":
                            "application/json"
                    },
                    body:
                        JSON.stringify({
                            url,
                            fileName:
                                fileNameValue
                        })
                }
            );

        const data =
            await response.json();

        if (
            !response.ok
        ) {

            throw new Error(
                data.error ||
                "Download failed."
            );
        }

        modelPathInput.value =
            data.model.path;

        selectedModel =
            data.model.path;

        setDownloadStatus(
            `Downloaded ${data.model.name}`
        );

        await loadModels();
    }
    catch (err) {

        setDownloadStatus(
            err.message,
            true
        );
    }
    finally {

        downloadModelButton.disabled =
            false;
    }
}

// =====================================================
// HELPERS
// =====================================================

function fileName(path) {

    return path
        .split(/[\\/]/)
        .pop();
}

function displayModelName(path) {

    const name = path
        .split(/[\\/]/)
        .pop()
        .replace(".gguf", "");

    return name
        .replace(/-Q.*$/i, "")
        .replace(/-Instruct.*$/i, "")
        .replace(/-chat.*$/i, "")
        .replace(/-it$/i, "");
}

// =====================================================
// EVENTS
// =====================================================

saveEngineButton
    ?.addEventListener(
        "click",
        async () => {

            try {

                await saveConfig();
            }
            catch (err) {

                setEngineStatus(
                    err.message,
                    true
                );
            }
        }
    );

startEngineButton
    ?.addEventListener(
        "click",
        async () => {

            try {

                await startEngine();
            }
            catch (err) {

                setEngineStatus(
                    err.message,
                    true
                );
            }
        }
    );

stopEngineButton
    ?.addEventListener(
        "click",
        async () => {

            try {

                await stopEngine();
            }
            catch (err) {

                setEngineStatus(
                    err.message,
                    true
                );
            }
        }
    );

refreshModelsButton
    ?.addEventListener(
        "click",
        loadModels
    );

downloadModelButton
    ?.addEventListener(
        "click",
        downloadModel
    );

modelSelect
    ?.addEventListener(
        "change",
        () => {

            if (
                modelSelect.value
            ) {

                selectedModels[0] =
                    modelSelect.value;

                modelPathInput.value =
                    modelSelect.value;

                activeModel.textContent =
                    fileName(
                        modelSelect.value
                    );

                renderModelSlots();
            }
        }
    );

// =====================================================
// INIT ENGINE
// =====================================================

(async () => {

    try {

        await loadConfig();

        await loadModels();
    }
    catch (err) {

        console.error(err);
    }
})();


// =====================================================
// PART 3 - CHAT + STREAMING
// =====================================================

const MAX_HISTORY_MESSAGES = 60;
const MAX_MESSAGE_CHARACTERS = 6000;

// -----------------------------------------------------
// GENERATION STATE
// -----------------------------------------------------

function setGenerating(value) {

    isGenerating = value;

    sendButton.disabled = value;


}

// -----------------------------------------------------
// SSE PARSER
// -----------------------------------------------------

function parseSse(block) {

    const lines =
        block.split("\n");

    const eventLine =
        lines.find(
            x =>
                x.startsWith(
                    "event:"
                )
        );

    const dataLine =
        lines.find(
            x =>
                x.startsWith(
                    "data:"
                )
        );

    return {

        event:
            eventLine
                ? eventLine
                    .slice(6)
                    .trim()
                : "message",

        data:
            dataLine
                ? JSON.parse(
                    dataLine
                        .slice(5)
                        .trim()
                )
                : {}
    };
}

// -----------------------------------------------------
// HISTORY TRIM
// -----------------------------------------------------

function trimForContext(messages) {

    const trimmed =
        messages.map(
            msg => ({

                role:
                    msg.role,

                content:
                    msg.content.length >
                        MAX_MESSAGE_CHARACTERS

                        ? msg.content.slice(
                            0,
                            MAX_MESSAGE_CHARACTERS
                        )

                        : msg.content
            })
        );

    const system =
        trimmed.filter(
            x =>
                x.role ===
                "system"
        );

    const history =
        trimmed.filter(
            x =>
                x.role !==
                "system"
        );

    return [

        ...system,

        ...history.slice(
            -MAX_HISTORY_MESSAGES
        )
    ];
}

// -----------------------------------------------------
// STREAM CHAT
// -----------------------------------------------------

async function streamChat(
    payload,
    onToken
) {

    const response =
        await fetch(
            "/api/chat",
            {
                method: "POST",
                headers: {
                    "Content-Type":
                        "application/json"
                },
                body:
                    JSON.stringify(
                        payload
                    )
            }
        );

    if (
        !response.ok &&
        !response.body
    ) {

        const error =
            await response.json();

        throw new Error(
            error.error ||
            "Chat failed."
        );
    }

    const reader =
        response.body.getReader();

    const decoder =
        new TextDecoder();

    let buffer = "";
    // let runningModel = null;

    while (true) {

        const {
            value,
            done
        } =
            await reader.read();

        if (done) {
            break;
        }

        buffer +=
            decoder.decode(
                value,
                {
                    stream: true
                }
            );

        const chunks =
            buffer.split(
                "\n\n"
            );

        buffer =
            chunks.pop() ||
            "";

        for (
            const chunk
            of chunks
        ) {

            const event =
                parseSse(
                    chunk
                );


            //                 if (
            //     event.event ===
            //     "model"
            // ) {

            //     runningModel =
            //         event.data.model;

            //     alert(
            //         `Running model: ${runningModel}`
            //     );
            // }





            if (
                event.event ===
                "token"
            ) {

                onToken(
                    event.data.content ||
                    ""
                );
            }

            if (
                event.event ===
                "error"
            ) {

                throw new Error(
                    event.data.error ||
                    "Engine error."
                );
            }
        }
    }
}



async function generateAnswer(
    modelPath,
    payload
) {

    let answer = "";

    await streamChat(
        {
            ...payload,
            modelPath
        },

        token => {
            answer += token;
        }
    );

    return answer;
}

// -----------------------------------------------------
// SEND MESSAGE
// -----------------------------------------------------

async function sendMessage() {

    if (
        !selectedModels[0] &&
        !selectedModels[1]
    ) {
        return;
    }

    if (
        isGenerating
    ) {
        return;
    }

    const question = $('#prompt').summernote('code');

    if (!question || question === '<p><br></p>') {
        return;
    }

    const models =
        selectedModels.filter(Boolean);

    if (models.length === 0) {

        alert("Select at least one model.");

        return;
    }

    $('#prompt').summernote('code', '');

    const session =
        getCurrentSession();

    if (
        !session
    ) {
        return;
    }

    if (
        session.messages
            .length === 0
    ) {

        const plainQuestion = $('<div>')
            .html(question)
            .text()
            .trim();

        if (session.messages.length === 0) {

            session.title = "Generating...";

            renderSessions();

            try {

                const response = await fetch("/api/title", {
                    method: "POST",
                    headers: {
                        "Content-Type": "application/json"
                    },
                    body: JSON.stringify({
                        text: plainQuestion
                    })
                });

                if (response.ok) {

                    const data =
                        await response.json();

                    session.title =
                        data.title || plainQuestion;
                }
                else {

                    session.title =
                        plainQuestion;
                }
            }
            catch {

                session.title =
                    plainQuestion;
            }

            saveSessions();

            renderSessions();
        }
    }

    const activeModels =
        pendingImages.length > 0
            ? models.filter(path => {

                const model =
                    availableModels.find(
                        m => m.path === path
                    );

                return model?.supportsVision === true;
            })
            : models;

    if (pendingImages.length > 0 && activeModels.length === 0) {

        alert(
            "Please select a vision-capable model before sending images."
        );

        return;
    }

    const compareMode =
        activeModels.length === 2;

    $('#prompt').summernote('reset');








    let persistedUserMessage = null;

    if (!incognitoMode && !session.isIncognito) {
        try {
            persistedUserMessage = await requestJson(`/api/chat/session/${encodeURIComponent(session.id)}/user-message`, {
                method: "POST",
                body: JSON.stringify({
                    content: question,
                    sender: "user"
                })
            });
        }
        catch (error) {
            console.error("Failed to persist user message", error);
        }
    }

    let uploadedDocuments = [];
    let uploadedImages = [];

    try {

        if (!incognitoMode && !session.isIncognito) {

            // ==========================================
            // CHECK VISION SUPPORT
            // ==========================================

            if (pendingImages.length > 0) {

                const hasVisionModel =
                    selectedModels.some(path => {

                        const model =
                            availableModels.find(
                                m => m.path === path
                            );

                        return model?.supportsVision === true;
                    });

                if (!hasVisionModel) {

                    alert(
                        "Please select a vision-capable model before sending images."
                    );

                    return;
                }
            }


            // ==========================================
            // UPLOAD ALL IMAGES
            // ==========================================

            if (pendingImages.length > 0) {

                uploadedImages =
                    await uploadPendingImages(
                        session.id,
                        persistedUserMessage.id
                    );
            }


            // ==========================================
            // UPLOAD ALL DOCUMENTS
            // ==========================================

            if (pendingDocuments.length > 0) {

                uploadedDocuments =
                    await uploadPendingDocuments(
                        session.id,
                        persistedUserMessage.id
                    );
            }
        }

    }
    catch (err) {

        alert("Attachment upload failed.");

        console.error(err);

        return;
    }

    const chatItem = {

        question,

        answer: "",

        timestamp:
            new Date().toISOString(),

        model:
            !compareMode
                ? displayModelName(activeModels[0])
                : undefined,

        documents:
            uploadedDocuments,

        images:
            uploadedImages
    };

    session.messages.push(
        chatItem
    );
    resetPendingAttachments();
    updateComposerPosition();



    renderSessions();

    let answerElement;
    let comparisonUI;

    if (compareMode) {

        comparisonUI =
            renderComparisonMessage(
                question,
                chatItem.timestamp,
                chatItem.documents,
                chatItem.images
            );
        const modelA =
            displayModelName(activeModels[0]);

        const modelB =
            displayModelName(activeModels[1]);

        comparisonUI.modelAHeader.querySelector(".modelATitle").textContent = modelA;
        comparisonUI.modelBHeader.querySelector(".modelBTitle").textContent = modelB;

        comparisonUI.modelAHeader.style.backgroundColor =
            getModelColor(modelA);

        comparisonUI.modelBHeader.style.backgroundColor =
            getModelColor(modelB);

        comparisonUI.modelAHeader.style.color = "white";
        comparisonUI.modelBHeader.style.color = "white";

    } else {

        answerElement =
            renderMessage(
                question,
                "",
                displayModelName(activeModels[0]),
                chatItem.timestamp,
                chatItem.documents,
                chatItem.images
            );
    }

    scrollToBottom();

    const history = [];

    session.messages.forEach(
        item => {

            history.push({
                role: "user",
                content:
                    item.question
            });

            if (
                item.answer
            ) {

                history.push({
                    role:
                        "assistant",
                    content:
                        item.answer
                });
            }
            else if (
                item.responses &&
                Array.isArray(item.responses)
            ) {

                const combined =
                    item.responses
                        .map(r => r.answer)

                        .join("\n\n");

                history.push({
                    role:
                        "assistant",
                    content:
                        combined
                });
            }
        }
    );




    const payload = {

        messages:
            trimForContext([
                {
                    role: "system",
                    content: systemPrompt.value.trim()
                },
                ...history
            ]),

        temperature: 0.7,

        sessionId: session.id,

        imageIds: uploadedImages.map(img => img.id),

        storeKnowledge,
        useKnowledgeContext
    };

    //See my payload
    console.log("Sending chat payload to AI:", payload);

    let fullAnswer =
        "";

    setGenerating(
        true
    );

    try {

        if (!compareMode) {

            const answer =
                await generateStreamingAnswer(
                    activeModels[0],
                    buildPayloadForModel(
                        activeModels[0],
                        payload
                    ),
                    answerElement
                );

            chatItem.answer =
                answer;

            if (!incognitoMode && !session.isIncognito && persistedUserMessage?.id) {
                try {
                    await fetch(`/api/chat/session/${encodeURIComponent(session.id)}/ai-response`, {
                        method: "POST",
                        headers: {
                            "Content-Type": "application/json"
                        },
                        body: JSON.stringify({
                            userMessageId: persistedUserMessage.id,
                            modelName: displayModelName(activeModels[0]),
                            content: answer
                        })
                    });
                }
                catch (error) {
                    console.error("Failed to persist assistant response", error);
                }
            }

            renderSessions();
        }


        else {

            comparisonUI.status.textContent =
                "Both models are Thinking...";

            //         comparisonUI.status.innerHTML = `
            // <img src="/images/loading.gif"
            //      alt="Loading"
            //      class="loadingGif">
            //`;

            const promiseA =
                generateStreamingAnswer(
                    models[0],
                    buildPayloadForModel(
                        models[0],
                        payload
                    ),
                    comparisonUI.modelA
                );

            const promiseB =
                generateStreamingAnswer(
                    models[1],
                    buildPayloadForModel(
                        models[1],
                        payload
                    ),
                    comparisonUI.modelB
                );

            const [answerA, answerB] =
                await Promise.all([
                    promiseA,
                    promiseB
                ]);




            comparisonUI.modelA.textContent =
                answerA;

            comparisonUI.modelB.textContent =
                answerB;

            comparisonUI.status.remove();

            comparisonUI.cards.classList.remove(
                "hidden"
            );

            scrollToBottom();

            chatItem.responses = [
                {
                    model: displayModelName(activeModels[0]),
                    answer: answerA
                },
                {
                    model: displayModelName(activeModels[1]),
                    answer: answerB
                }
            ];



            delete chatItem.answer;

            if (!incognitoMode && !session.isIncognito && persistedUserMessage?.id) {
                try {
                    await fetch(`/api/chat/session/${encodeURIComponent(session.id)}/ai-response`, {
                        method: "POST",
                        headers: {
                            "Content-Type": "application/json"
                        },
                        body: JSON.stringify({
                            userMessageId: persistedUserMessage.id,
                            modelName: displayModelName(activeModels[0]),
                            content: answerA
                        })
                    });

                    await fetch(`/api/chat/session/${encodeURIComponent(session.id)}/ai-response`, {
                        method: "POST",
                        headers: {
                            "Content-Type": "application/json"
                        },
                        body: JSON.stringify({
                            userMessageId: persistedUserMessage.id,
                            modelName: displayModelName(activeModels[1]),
                            content: answerB
                        })
                    });
                }
                catch (error) {
                    console.error("Failed to persist comparison responses", error);
                }
            }
        }

        renderSessions();
    }
    catch (err) {

        if (!compareMode && answerElement) {

            answerElement.querySelector(".responseLoadingGif")?.remove();

            answerElement.querySelector(".responseContent").textContent =
                err.message;
        }

        console.error(err);
    }
    finally {

        setGenerating(
            false
        );



        promptInput.focus();
    }
}

function buildPayloadForModel(modelPath, basePayload) {
    const model = availableModels.find(m => m.path === modelPath);
    const includeImages = Boolean(
        basePayload.imageIds?.length &&
        model?.supportsVision === true
    );

    return {
        ...basePayload,
        imageIds: includeImages
            ? basePayload.imageIds
            : []
    };
}



async function generateStreamingAnswer(
    modelPath,
    payload,
    outputElement
) {

    let answer = "";
    let loadingRemoved = false;

    outputElement.classList.add("streaming");

    await streamChat(
        {
            ...payload,
            modelPath
        },

        token => {
            // Remove loading gif on first token
            const gif = outputElement.querySelector(".loadingGif");
            if (gif) gif.remove();

            outputElement.classList.remove("loading");
            answer += token;
            outputElement.textContent = answer;
            scrollToBottom();
        }
    );

    outputElement.classList.remove("streaming");

    return answer;
}



// -----------------------------------------------------
// SEND EVENTS
// -----------------------------------------------------

sendButton
    ?.addEventListener(
        "click",
        sendMessage
    );

promptInput
    ?.addEventListener(
        "keydown",
        event => {

            if (
                event.key ===
                "Enter" &&
                !event.shiftKey
            ) {

                event.preventDefault();

                sendMessage();
            }
        }
    );

const expander =
    document.getElementById(
        "composerExpander"
    );

let isDragging = false;
let startY = 0;
let startHeight = 110;

expander?.addEventListener(
    "mousedown",
    (e) => {

        const editor =
            document.querySelector(
                ".note-editable"
            );

        isDragging = true;

        startY = e.clientY;

        startHeight =
            editor.offsetHeight;

        e.preventDefault();
    }
);

document.addEventListener(
    "mousemove",
    (e) => {

        if (!isDragging) return;

        const editor =
            document.querySelector(
                ".note-editable"
            );

        const delta =
            startY - e.clientY;

        const newHeight =
            Math.max(
                110,
                Math.min(
                    startHeight + delta,
                    500
                )
            );

        editor.style.minHeight =
            `${newHeight}px`;

        editor.style.maxHeight =
            `${newHeight}px`;

        composerExpanded =
            newHeight > 200;


    }
);

document.addEventListener(
    "mouseup",
    () => {

        isDragging = false;
    }
);


const sidebar =
    document.querySelector("aside");

const sidebarExpander =
    document.getElementById(
        "sidebarExpander"
    );

let resizingSidebar = false;

sidebarExpander?.addEventListener(
    "mousedown",
    () => {
        resizingSidebar = true;
        document.body.style.userSelect = "none";
    }
);

document.addEventListener(
    "mousemove",
    (e) => {

        if (!resizingSidebar) return;

        const newWidth =
            Math.max(
                300,
                Math.min(
                    e.clientX - 70,
                    890
                )
            );

        sidebar.style.width =
            `${newWidth}px`;

        sidebar.style.minWidth =
            `${newWidth}px`;

        sidebar.style.maxWidth =
            `${newWidth}px`;
    }
);

document.addEventListener(
    "mouseup",
    () => {

        resizingSidebar = false;

        document.body.style.userSelect =
            "";
    }
);





document.addEventListener("click", (e) => {

    const btn = e.target.closest(".expandResponseBtn");
    if (!btn) return;

    const card = btn.closest(".aiCard");

    const modal =
        document.getElementById("ExpandModal");

    const content =
        document.getElementById("comparisonExpandContent");

    content.innerHTML = "";

    // Single-column layout
    content.classList.remove("grid-cols-2");
    content.classList.add("grid-cols-1");

    const clone = card.cloneNode(true);

    clone.style.height = "100%";

    clone.querySelectorAll(
        ".splitExpandBtn, .expandResponseBtn"
    ).forEach(btn => btn.remove());

    const header = clone.querySelector(".aiHeader");

    const closeBtn = document.createElement("button");

    closeBtn.className = "responseCloseBtn";

    closeBtn.innerHTML = `✕`;

    closeBtn.onclick = () => {
        document
            .getElementById("ExpandModal")
            .classList.add("hidden");
    };

    header.appendChild(closeBtn);


    const body = clone.querySelector(".aiBody");

    body.style.height = "100%";
    body.style.maxHeight = "none";
    body.style.overflowY = "auto";

    content.appendChild(clone);
    expandModalMoveable.resetPosition();
    modal.classList.remove("hidden");
});




document
    .getElementById(
        "closeResponseModal"
    )
    ?.addEventListener(
        "click",
        () => {

            document
                .getElementById(
                    "responseModal"
                )
                .classList.add(
                    "hidden"
                );
        }
    );


document.addEventListener("click", (e) => {

    const btn = e.target.closest(".splitExpandBtn");

    if (!btn) return;

    const comparisonCards =
        btn.closest(".comparisonCards");

    if (!comparisonCards) return;

    const cards =
        comparisonCards.querySelectorAll(".aiCard");

    const modal =
        document.getElementById(
            "ExpandModal"
        );

    const content =
        document.getElementById(
            "comparisonExpandContent"
        );

    content.innerHTML = "";

    content.classList.remove("grid-cols-1");
    content.classList.add("grid-cols-2");

    cards.forEach(card => {

        const clone = card.cloneNode(true);

        clone.style.height = "100%";

        // Remove all expand buttons in modal
        clone.querySelectorAll(
            ".splitExpandBtn, .expandResponseBtn"
        ).forEach(btn => btn.remove());

        const closeBtn = document.createElement("button");

        closeBtn.className = "responseCloseBtn";

        closeBtn.innerHTML = ` ✕ `;

        closeBtn.onclick = () => {

            clone.remove();

            const remaining =
                content.querySelectorAll(".aiCard");

            if (remaining.length === 1) {

                content.classList.remove("grid-cols-2");
                content.classList.add("grid-cols-1");

                remaining[0].style.width = "100%";
            }

            if (remaining.length === 0) {

                modal.classList.add("hidden");
            }
        };

        clone.querySelector(".aiHeader")
            .appendChild(closeBtn);

        const body =
            clone.querySelector(".aiBody");

        body.style.maxHeight = "none";
        body.style.height = "100%";
        body.style.overflowY = "auto";

        content.appendChild(clone);
    });

    expandModalMoveable.resetPosition();
    modal.classList.remove("hidden");
});

document
    .getElementById("closeComparisonExpand")
    .addEventListener("click", () => {

        document
            .getElementById(
                "ExpandModal"
            )
            .classList.add("hidden");

        expandModalMoveable.resetPosition();
    });


document
    .getElementById(
        "halfExpandBackdrop"
    )
    .addEventListener(
        "click",
        () => {

            document
                .querySelectorAll(
                    ".halfExpanded"
                )
                .forEach(card =>
                    card.classList.remove(
                        "halfExpanded"
                    )
                );

            document
                .getElementById(
                    "halfExpandBackdrop"
                )
                .classList.add(
                    "hidden"
                );
        }
    );

// =====================================================
// END OF FILE
// =====================================================

var tabId = sessionStorage.getItem('tabId');
if (!tabId) {
    tabId = Math.random().toString(36).substring(2, 15) + Math.random().toString(36).substring(2, 15);
    sessionStorage.setItem('tabId', tabId);
}

window.addEventListener("unload", () => {
    navigator.sendBeacon(
        "/api/client-disconnected?tabId=" + encodeURIComponent(tabId)
    );
});

setInterval(() => {
    fetch("/api/ping?tabId=" + encodeURIComponent(tabId), {
        method: "POST"
    }).catch(function () { });
}, 5000);



// function updateVisionSupport() {

//     const hasImage =
//         pendingImage !== null ||
//         document.querySelector(".note-editable img") !== null;

//     document.querySelectorAll(".model-chip").forEach((chip, index) => {

//         const model = availableModels[index];

//         chip.classList.toggle(
//             "noVision",
//             hasImage && !model.supportsVision
//         );

//         if (hasImage && !model.supportsVision) {
//             selectedModels =
//                 selectedModels.filter(x => x !== model.path);
//         }
//     });
// }

// function updateVisionSupport() {

//     const hasImage =
//         pendingImages.length > 0 ||
//         document.querySelector(".note-editable img") !== null;

//     document.querySelectorAll(".model-chip").forEach((chip, index) => {

//         const selectedPath = selectedModels[index];

//         const model =
//             availableModels.find(x => x.path === selectedPath);

//         if (!model) {
//             chip.classList.remove("noVision");
//             return;
//         }

//         chip.classList.toggle(
//             "noVision",
//             hasImage && !model.supportsVision
//         );

//         // Don't modify selectedModels here.
//         // Just update the visual state.
//     });
// }


function updateVisionSupport() {

    const hasImage =
        pendingImages.length > 0 ||
        document.querySelector(".note-editable img") !== null;

    document.querySelectorAll(".model-chip").forEach((chip, index) => {

        const selectedPath = selectedModels[index];

        const model =
            availableModels.find(x => x.path === selectedPath);

        if (!model) {
            chip.classList.remove("noVision");

            // IMPORTANT: keep selector clickable
            chip.style.pointerEvents = "auto";
            chip.style.cursor = "pointer";

            return;
        }

        const unsupported =
            hasImage && !model.supportsVision;

        chip.classList.toggle(
            "noVision",
            unsupported
        );

        // IMPORTANT:
        // Even when noVision is present,
        // the model selector MUST remain clickable.
        chip.style.pointerEvents = "auto";
        chip.style.cursor = "pointer";
        chip.disabled = false;
    });
}

// =============================
// Initialize movable popups
// =============================

const expandModalMoveable = new ModalMoveable("#expandModalWindow", "#expandModalHeader");


// =============================
// My profile
// =============================

const userAvatar = document.getElementById("userAvatar");
const desktopMenu = document.getElementById("desktopMenu");

userAvatar.addEventListener("click", (e) => {
    e.stopPropagation();
    desktopMenu.classList.toggle("hidden");
});

document.addEventListener("click", () => {
    desktopMenu.classList.add("hidden");
});

desktopMenu.addEventListener("click", (e) => {
    e.stopPropagation();
});


contactUsBtn?.addEventListener("click", async () => {

    desktopMenu.classList.add("hidden");

    console.log("Contact Us clicked");

    try {

        const response = await fetch("/api/open-support");

        console.log(response.status);

        const result = await response.text();

        console.log(result);

    }
    catch (err) {

        console.error(err);

        alert("Unable to open Support Portal.");

    }

});

