// =====================================================
// UI INITIALIZATION
// =====================================================

document.getElementById("settingsToggle")?.addEventListener("click", () => {
  document.getElementById("settingsPanel")?.classList.toggle("hidden");
});

async function loadCurrentUserDisplay() {
  try {
    const response = await fetch("/api/license/current-user");

    console.log("Current user API status:", response.status);

    if (!response.ok) {
      console.error("Current user API failed:", response.status);
      return;
    }

    const user = await response.json();

    const userName = document.getElementById("userName");
    const userAvatar = document.getElementById("userAvatar");

    if (!userName || !userAvatar) {
      console.error("userName or userAvatar element not found.");
      return;
    }

    // Display Cname (no space between first name and first letter of lastname, e.g. "AvankaE")
    let displayName = "";
    if (user.firstName && user.lastName) {
      displayName = user.firstName.trim() + user.lastName.trim().charAt(0);
    } else if (user.cname) {
      displayName = user.cname.replace(/^(\S+)\s+(\S)$/, "$1$2");
    } else {
      displayName = user.cname || "";
    }
    userName.textContent = displayName;

    // First letter of FirstName
    const firstInitial = user.firstName?.trim().charAt(0).toUpperCase() || "";

    // First letter of LastName
    const lastInitial = user.lastName?.trim().charAt(0).toUpperCase() || "";

    // Display initials
    userAvatar.textContent = firstInitial + lastInitial;
  } catch (error) {
    console.error("Failed to load current user:", error);
  }
}

loadCurrentUserDisplay();

const popup = document.getElementById("desktopPopup");
const popupTitle = document.getElementById("popupTitle");
const popupMessage = document.getElementById("popupMessage");

function showPopup(title, message) {
  popupTitle.textContent = title;
  popupMessage.textContent = message;
  popup.classList.remove("hidden");
}

document.getElementById("privateChatBtn")?.addEventListener("click", () => {
  showPopup("", "Private Chat is not available in the Desktop version.");
});

document.getElementById("myLinksBtn")?.addEventListener("click", () => {
  showPopup("", "My Links is currently under construction.");
});

document.getElementById("workpadBtn")?.addEventListener("click", () => {
  showPopup("", "Workpad is currently under construction.");
});

document.getElementById("closeDesktopPopup")?.addEventListener("click", () => {
  popup.classList.add("hidden");
});

popup?.addEventListener("click", (e) => {
  if (e.target === popup) {
    popup.classList.add("hidden");
  }
});

const uploadDocumentBtn = document.getElementById("uploadDocumentBtn");

const documentFile = document.getElementById("documentFile");

const imageFile = document.getElementById("imageFile");

const attachMenu = document.getElementById("attachMenu");

// Show/Hide attachment menu
uploadDocumentBtn?.addEventListener("click", (e) => {
  e.stopPropagation();

  attachMenu.classList.toggle("hidden");
});

// =====================================================
// DOWNLOAD AI ENGINES MODAL + LICENSE + AUTO HARDWARE
// =====================================================
const downloadDesktopBtn = document.getElementById("downloadDesktopBtn");
const downloadPageModal = document.getElementById("downloadPageModal");
const closeDownloadPageModal = document.getElementById(
  "closeDownloadPageModal",
);
const modelEngineList = document.getElementById("modelEngineList");
const btnDownloadSelectedModel = document.getElementById(
  "btnDownloadSelectedModel",
);
const btnDownloadSelectedText = document.getElementById(
  "btnDownloadSelectedText",
);
const btnStartChatting = document.getElementById("btnStartChatting");

// License Agreement Modal elements
const modelLicenseModal = document.getElementById("modelLicenseModal");
const closeLicenseModalBtn = document.getElementById("closeLicenseModalBtn");
const cancelLicenseBtn = document.getElementById("cancelLicenseBtn");
const acceptLicenseDownloadBtn = document.getElementById(
  "acceptLicenseDownloadBtn",
);
const licenseAgreeCheckbox = document.getElementById("licenseAgreeCheckbox");
const licenseModalTitle = document.getElementById("licenseModalTitle");
const licenseModalSubtitle = document.getElementById("licenseModalSubtitle");
const licenseModalName = document.getElementById("licenseModalName");
const licenseModalProvider = document.getElementById("licenseModalProvider");
const licenseModalText = document.getElementById("licenseModalText");
const licenseAgreeLabel = document.getElementById("licenseAgreeLabel");

async function autoConfigureHardwareForModel(modelPath) {
  if (!modelPath) return null;
  try {
    const res = await fetch("/api/engine/auto-select", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ modelPath, applyConfig: true }),
    });
    if (!res.ok) return null;
    const plan = await res.json();

    if (typeof gpuLayersInput !== "undefined" && gpuLayersInput) {
      gpuLayersInput.value = plan.gpuLayers ?? 0;
    }
    if (
      typeof contextSizeInput !== "undefined" &&
      contextSizeInput &&
      plan.recommendedContextSize
    ) {
      contextSizeInput.value = plan.recommendedContextSize;
    }
    if (typeof setEngineStatus === "function") {
      setEngineStatus(
        `Auto hardware: ${plan.label || plan.executionMode}`,
        Boolean(plan.memoryWarning),
      );
    }
    return plan;
  } catch (err) {
    console.warn("Auto hardware selection error:", err);
    return null;
  }
}

const DEFAULT_MODEL_CATALOG = [
  {
    id: "llama-q4",
    name: "Llama 3.2 3B Instruct (Q4_K_M)",
    fileName: "Llama-3.2-3B-Instruct-Q4_K_M.gguf",
    size: "~2.0 GB",
    sizeBytes: 2168981094,
    licenseKey: "llama-q4",
    licenseName: "Llama 3.2 Community License",
    description:
      "Best overall reasoning and writing quality for everyday desktop workflows. Requires ~2.0 GB disk space and 4 GB RAM/VRAM.",
    badge: "Recommended",
    url: "https://huggingface.co/smarttasks/Llama-3.2-3B-Instruct-GGUF/resolve/main/Llama-3.2-3B-Instruct-Q4_K_M.gguf?download=true",
  },
  {
    id: "llama-q8",
    name: "Llama 3.2 3B Instruct (Q8_0)",
    fileName: "Llama-3.2-3B-Instruct-Q8_0.gguf",
    size: "~3.4 GB",
    sizeBytes: 3670000000,
    licenseKey: "llama-q8",
    licenseName: "Llama 3.2 Community License",
    description:
      "Near-lossless 8-bit precision for sharper analysis, coding, and nuanced responses. Requires ~3.4 GB disk space and 6 GB RAM/VRAM.",
    badge: "High Accuracy",
    url: "https://huggingface.co/smarttasks/Llama-3.2-3B-Instruct-GGUF/resolve/main/Llama-3.2-3B-Instruct-Q8_0.gguf?download=true",
  },
  {
    id: "qwen-35b",
    name: "Qwen 3.6 35B-A3B (MoE)",
    fileName: "Qwen3.6-35B-A3B-Q4_K_M.gguf",
    size: "~21.3 GB",
    sizeBytes: 22870000000,
    licenseKey: "qwen-35b",
    licenseName: "Apache License 2.0",
    description:
      "Hybrid Mixture-of-Experts model (35B total, 3B active) for deep reasoning and complex workflows. Requires ~21.3 GB disk space and 24 GB VRAM or 32 GB RAM.",
    badge: "Powerhouse MoE",
    url: "https://huggingface.co/ggml-org/Qwen3.6-35B-A3B-GGUF/resolve/main/Qwen3.6-35B-A3B-Q4_K_M.gguf?download=true",
  },
  {
    id: "tinyllama",
    name: "TinyLlama 1.1B Chat",
    fileName: "TinyLlama-1.1B-Chat-v1.0-Q3_K_M.gguf",
    size: "~548 MB",
    sizeBytes: 574619648,
    licenseKey: "tinyllama",
    licenseName: "Apache License 2.0",
    description:
      "Ultra-fast responses ideal for older laptops or low-memory devices. Requires only ~548 MB disk space and 2 GB RAM.",
    badge: "Fast & Lightweight",
    url: "https://huggingface.co/tensorblock/TinyLlama-1.1B-Chat-v1.0-GGUF/resolve/main/TinyLlama-1.1B-Chat-v1.0-Q3_K_M.gguf?download=true",
  },
];

let modelCatalog = DEFAULT_MODEL_CATALOG.map((m) => ({ ...m }));
let selectedDownloadModelId = "llama-q4";
let downloadProgressMap = {};
let downloadPollTimers = {};
let pendingLicenseModel = null;
let detectedHardwareSnapshot = null;
let downloadCompletedInModal = false;

function isModelInstalled(fileName) {
  const norm = (f) => (f || "").split(/[\\/]/).pop().toLowerCase();
  return (availableModels || []).some((m) => norm(m.path) === norm(fileName));
}

function getInstalledModelPath(fileName) {
  const norm = (f) => (f || "").split(/[\\/]/).pop().toLowerCase();
  const found = (availableModels || []).find(
    (m) => norm(m.path) === norm(fileName),
  );
  return found ? found.path : null;
}

function renderHardwareSummary(hw) {
  detectedHardwareSnapshot = hw;
}

function getHardwareBadgeHtml(plan) {
  if (!plan) return "";
  if (plan.memoryWarning) {
    return `<span class="text-[10px] font-semibold px-2 py-0.5 rounded-full bg-amber-50 text-amber-700 border border-amber-200" title="${escapeHtmlAttr(plan.reason || "")}">⚠ ${escapeHtmlAttr(plan.label || "Low Memory")}</span>`;
  }
  const mode = (plan.executionMode || "cpu").toLowerCase();
  if (mode === "gpu") {
    return `<span class="text-[10px] font-semibold px-2 py-0.5 rounded-full bg-emerald-50 text-emerald-700 border border-emerald-200" title="${escapeHtmlAttr(plan.reason || "")}">⚡ Auto: GPU</span>`;
  }
  if (mode === "hybrid") {
    return `<span class="text-[10px] font-semibold px-2 py-0.5 rounded-full bg-sky-50 text-sky-700 border border-sky-200" title="${escapeHtmlAttr(plan.reason || "")}">🔀 Auto: GPU+RAM (${plan.gpuLayers}/${plan.estimatedTotalLayers})</span>`;
  }
  return `<span class="text-[10px] font-semibold px-2 py-0.5 rounded-full bg-slate-100 text-slate-600 border border-slate-200" title="${escapeHtmlAttr(plan.reason || "")}">🧠 Auto: CPU/RAM</span>`;
}

function escapeHtmlAttr(str) {
  return String(str || "")
    .replace(/&/g, "&amp;")
    .replace(/"/g, "&quot;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;");
}

function getActiveDownloadingModel() {
  return (
    modelCatalog.find(
      (m) =>
        downloadProgressMap[m.id] &&
        downloadProgressMap[m.id].status === "downloading",
    ) || null
  );
}

function renderDownloadModelCards() {
  if (!modelEngineList) return;

  const activeDownload = getActiveDownloadingModel();
  const isAnyDownloading = !!activeDownload;
  const isSelectionLocked = downloadCompletedInModal || isAnyDownloading;

  modelEngineList.innerHTML = modelCatalog
    .map((m) => {
      const isSelected = m.id === selectedDownloadModelId;
      const installed = isModelInstalled(m.fileName);
      const prog = downloadProgressMap[m.id];
      const isDownloading = prog && prog.status === "downloading";
      const isFailed = prog && prog.status === "failed";
      const pct = isDownloading ? prog.percent || 0 : installed ? 100 : 0;

      const cardBorder = isSelected
        ? "border-[1.8px] border-[#1e3270] bg-[#f5f8ff] shadow-[0_2px_10px_rgba(30,50,112,0.08)]"
        : "border border-slate-200 bg-white hover:border-slate-300";

      const badgeClass = isSelected
        ? "bg-[#1e3270] text-white"
        : "bg-[#e8edf7] text-[#334155]";

      const radioCircle = isSelected
        ? `<span class="w-[18px] h-[18px] rounded-full border-[2px] border-[#1e3270] flex items-center justify-center shrink-0 mt-0.5 bg-white">
           <span class="w-[9px] h-[9px] rounded-full bg-[#1e3270]"></span>
         </span>`
        : `<span class="w-[18px] h-[18px] rounded-full border-[1.8px] border-slate-300 shrink-0 mt-0.5 bg-white"></span>`;

      let progressBlock = "";
      if (isDownloading) {
        const mbDown = ((prog.downloadedBytes || 0) / (1024 * 1024)).toFixed(0);
        const mbTotal =
          prog.totalBytes > 0
            ? (prog.totalBytes / (1024 * 1024)).toFixed(0)
            : "?";
        progressBlock = `
        <div class="mt-2.5 space-y-1.5">
          <div class="flex items-center justify-between gap-2 text-[11px] font-medium text-[#1e3270]">
            <span>Downloading (${mbDown} MB / ${mbTotal} MB)...</span>
            <div class="flex items-center gap-2">
              <span class="font-bold">${pct}%</span>
              <button type="button" data-stop-model-id="${escapeHtmlAttr(m.id)}"
                class="px-2 py-0.5 text-[10.5px] font-semibold text-red-600 hover:text-white bg-red-50 hover:bg-red-600 border border-red-200 rounded-md transition-colors cursor-pointer">
                Stop
              </button>
            </div>
          </div>
          <div class="w-full bg-slate-200/80 h-1.5 rounded-full overflow-hidden">
            <div class="bg-[#1e3270] h-full transition-all duration-300" style="width:${pct}%"></div>
          </div>
        </div>`;
      } else if (isFailed) {
        progressBlock = `
        <div class="mt-2 text-[11px] font-medium text-red-600">
          Download failed: ${escapeHtmlAttr(prog.error || "Network error")}. Click Download to retry.
        </div>`;
      } else if (prog && prog.status === "cancelled") {
        progressBlock = `
        <div class="mt-2 text-[11px] font-medium text-slate-500">
          Download stopped. Click Download to start again.
        </div>`;
      }

      const installedPill = installed
        ? `<span class="text-[10.5px] font-semibold px-2 py-0.5 rounded-full bg-emerald-50 text-emerald-700 border border-emerald-200">Installed ✓</span>`
        : "";

      const cardCursor = downloadCompletedInModal
        ? "cursor-not-allowed opacity-65"
        : isAnyDownloading
          ? isDownloading
            ? "cursor-default"
            : "cursor-not-allowed opacity-55"
          : "cursor-pointer";

      return `
      <div class="rounded-xl px-4 py-3.5 transition-all select-none ${cardCursor} ${cardBorder}"
           data-model-id="${escapeHtmlAttr(m.id)}"
           aria-disabled="${isSelectionLocked ? "true" : "false"}">
        <div class="flex items-start gap-3.5">
          ${radioCircle}
          <div class="flex-1 min-w-0">
            <div class="flex items-center justify-between gap-2 flex-wrap">
              <div class="flex items-center gap-2 min-w-0">
                <h4 class="font-bold text-[#0f172a] text-[14.5px] leading-snug">${escapeHtmlAttr(m.name)}</h4>
                ${installedPill}
              </div>
              <span class="text-[11px] font-semibold px-2.5 py-0.5 rounded-full whitespace-nowrap ${badgeClass}">
                ${escapeHtmlAttr(m.badge)}
              </span>
            </div>
            <p class="text-[12.5px] text-slate-500 leading-relaxed mt-1">
              ${escapeHtmlAttr(m.description)}
            </p>
            ${progressBlock}
          </div>
        </div>
      </div>`;
    })
    .join("");

  modelEngineList.querySelectorAll("[data-model-id]").forEach((card) => {
    card.addEventListener("click", () => {
      if (downloadCompletedInModal || getActiveDownloadingModel()) return;
      selectedDownloadModelId = card.getAttribute("data-model-id");
      renderDownloadModelCards();
      updateDownloadFooterControls();
    });
  });

  modelEngineList
    .querySelectorAll("[data-stop-model-id]")
    .forEach((stopBtn) => {
      stopBtn.addEventListener("click", async (e) => {
        e.stopPropagation();
        const stopId = stopBtn.getAttribute("data-stop-model-id");
        const targetModel = modelCatalog.find((m) => m.id === stopId);
        if (targetModel) {
          await cancelModelDownload(targetModel);
        }
      });
    });
}

function updateDownloadFooterControls() {
  const selected =
    modelCatalog.find((m) => m.id === selectedDownloadModelId) ||
    modelCatalog[0];
  const installed = selected ? isModelInstalled(selected.fileName) : false;
  const activeDownload = getActiveDownloadingModel();
  const activeProg = activeDownload
    ? downloadProgressMap[activeDownload.id]
    : null;
  const isDownloading = !!activeDownload;

  if (btnStartChatting) {
    btnStartChatting.classList.add("hidden");
  }

  if (btnDownloadSelectedModel && btnDownloadSelectedText) {
    if (downloadCompletedInModal) {
      btnDownloadSelectedModel.disabled = true;
      btnDownloadSelectedText.textContent = "Downloaded";
    } else if (isDownloading) {
      btnDownloadSelectedModel.disabled = true;
      btnDownloadSelectedText.textContent = `Downloading ${activeProg?.percent || 0}%`;
    } else if (installed) {
      btnDownloadSelectedModel.disabled = false;
      btnDownloadSelectedText.textContent = "Use Model";
    } else {
      btnDownloadSelectedModel.disabled = false;
      btnDownloadSelectedText.textContent = "Download";
    }
  }
}

async function cancelModelDownload(model) {
  if (!model) return;
  if (downloadPollTimers[model.id]) {
    clearInterval(downloadPollTimers[model.id]);
    delete downloadPollTimers[model.id];
  }

  try {
    await fetch("/api/models/download-cancel", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ fileName: model.fileName }),
    });
  } catch (err) {
    console.warn("Cancel download error:", err);
  }

  downloadProgressMap[model.id] = {
    status: "cancelled",
    percent: 0,
    downloadedBytes: 0,
    totalBytes: model.sizeBytes || 0,
  };
  renderDownloadModelCards();
  updateDownloadFooterControls();
}

async function pollModelDownloadStatus(model) {
  if (!model) return "idle";
  if (isModelInstalled(model.fileName)) {
    downloadProgressMap[model.id] = { status: "completed", percent: 100 };
    renderDownloadModelCards();
    updateDownloadFooterControls();
    return "completed";
  }

  try {
    const res = await fetch(
      `/api/models/download-status?fileName=${encodeURIComponent(model.fileName)}`,
    );
    if (!res.ok) return "idle";
    const prog = await res.json();
    downloadProgressMap[model.id] = prog;

    if (prog.status === "downloading") {
      startPolling(model);
    } else if (prog.status === "completed") {
      downloadCompletedInModal = true;
      await loadModels();
      const installedPath = getInstalledModelPath(model.fileName);
      if (installedPath) {
        selectedModels[0] = installedPath;
        saveSelectedModels();
        renderModelSlots();
        await autoConfigureHardwareForModel(installedPath, { showToast: true });
      }
      renderDownloadModelCards();
      updateDownloadFooterControls();
      downloadPageModal?.classList.add("hidden");
      openPostDownloadGuideModal();
      return "completed";
    }

    renderDownloadModelCards();
    updateDownloadFooterControls();
    return prog.status || "idle";
  } catch (err) {
    console.error("Download status poll error:", err);
    return "idle";
  }
}

function startPolling(model) {
  if (!model || downloadPollTimers[model.id]) return;
  downloadPollTimers[model.id] = setInterval(async () => {
    const status = await pollModelDownloadStatus(model);
    if (status !== "downloading") {
      clearInterval(downloadPollTimers[model.id]);
      delete downloadPollTimers[model.id];
    }
  }, 750);
}

function setLicenseAgreeEnabled(enabled) {
  if (licenseAgreeCheckbox) {
    licenseAgreeCheckbox.disabled = !enabled;
    if (!enabled) licenseAgreeCheckbox.checked = false;
  }
  const agreeRow = document.getElementById("licenseAgreeRow");
  if (agreeRow) {
    agreeRow.classList.toggle("opacity-50", !enabled);
    agreeRow.classList.toggle("cursor-not-allowed", !enabled);
    agreeRow.classList.toggle("cursor-pointer", enabled);
  }
}

function checkLicenseScrolledToBottom() {
  if (!licenseModalText || !licenseAgreeCheckbox) return;
  const atBottom =
    licenseModalText.scrollTop + licenseModalText.clientHeight >=
    licenseModalText.scrollHeight - 4;
  if (atBottom) {
    setLicenseAgreeEnabled(true);
  }
}

function openModelLicenseModal(model) {
  if (!model || !modelLicenseModal) {
    triggerModelDownload(model);
    return;
  }

  pendingLicenseModel = model;
  const licenseInfo = (window.MODEL_LICENSES &&
    window.MODEL_LICENSES[model.licenseKey || model.id]) || {
    modelName: model.name,
    provider: "Open-Weight Model",
    licenseName: model.licenseName || "Open Model License",
    text: `By downloading and using ${model.name}, you agree to comply with the upstream model license terms published on Hugging Face.`,
  };

  if (licenseModalTitle)
    licenseModalTitle.textContent = `License Agreement — ${licenseInfo.modelName || model.name}`;
  if (licenseModalSubtitle)
    licenseModalSubtitle.textContent =
      "You must review and accept this AI Engine license criteria before the download.\nYou may use the vertical scroll provided to browse the full agreement.";
  if (licenseModalName)
    licenseModalName.textContent =
      licenseInfo.licenseName || model.licenseName || "Model License";
  if (licenseModalProvider)
    licenseModalProvider.textContent = licenseInfo.provider || "";
  if (licenseModalText) {
    licenseModalText.textContent = licenseInfo.text || "";
    licenseModalText.scrollTop = 0;
  }
  if (licenseAgreeLabel) {
    licenseAgreeLabel.textContent = `I have read and agree to the ${licenseInfo.licenseName || "license"} terms for downloading and using ${model.name} locally.`;
  }
  setLicenseAgreeEnabled(false);
  if (acceptLicenseDownloadBtn) acceptLicenseDownloadBtn.disabled = true;

  modelLicenseModal.classList.remove("hidden");
  requestAnimationFrame(() => {
    if (licenseModalText) licenseModalText.scrollTop = 0;
    checkLicenseScrolledToBottom();
  });
}

function closeModelLicenseModal() {
  pendingLicenseModel = null;
  setLicenseAgreeEnabled(false);
  if (acceptLicenseDownloadBtn) acceptLicenseDownloadBtn.disabled = true;
  modelLicenseModal?.classList.add("hidden");
}

licenseModalText?.addEventListener("scroll", checkLicenseScrolledToBottom);

document.getElementById("licenseAgreeRow")?.addEventListener("click", (e) => {
  if (licenseAgreeCheckbox?.disabled) {
    e.preventDefault();
    showSessionNotification(
      "Please scroll to the bottom and read the entire license agreement before agreeing.",
      true,
      10000,
    );
  }
});

licenseAgreeCheckbox?.addEventListener("change", () => {
  if (acceptLicenseDownloadBtn) {
    acceptLicenseDownloadBtn.disabled = !licenseAgreeCheckbox.checked;
  }
});

closeLicenseModalBtn?.addEventListener("click", closeModelLicenseModal);
cancelLicenseBtn?.addEventListener("click", closeModelLicenseModal);
acceptLicenseDownloadBtn?.addEventListener("click", async () => {
  if (!licenseAgreeCheckbox?.checked || !pendingLicenseModel) return;
  if (getActiveDownloadingModel()) return;
  const modelToDownload = pendingLicenseModel;
  closeModelLicenseModal();
  await triggerModelDownload(modelToDownload);
});

async function triggerModelDownload(model) {
  if (!model) return;
  downloadProgressMap[model.id] = {
    status: "downloading",
    percent: 0,
    downloadedBytes: 0,
    totalBytes: model.sizeBytes || 0,
  };
  renderDownloadModelCards();
  updateDownloadFooterControls();

  let lastErr = null;
  for (let attempt = 1; attempt <= 2; attempt++) {
    try {
      const res = await fetch("/api/models/download-v2", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ url: model.url, fileName: model.fileName }),
      });
      const text = await res.text();
      let data = {};
      try {
        data = text ? JSON.parse(text) : {};
      } catch (_) { }

      if (!res.ok) {
        throw new Error(
          data.error || data.message || `Server returned HTTP ${res.status}`,
        );
      }
      startPolling(model);
      return;
    } catch (err) {
      lastErr = err;
      if (attempt < 2) {
        await new Promise((r) => setTimeout(r, 600));
      }
    }
  }

  const msg =
    lastErr && /failed to fetch/i.test(lastErr.message || "")
      ? "Could not reach the local Anzee app server. Please make sure the app is running and retry."
      : lastErr?.message || "Failed to initiate model download.";
  downloadProgressMap[model.id] = { status: "failed", error: msg };
  renderDownloadModelCards();
  updateDownloadFooterControls();
}

async function openModelDownloadModal(isMandatory = false) {
  downloadCompletedInModal = false;
  try {
    const res = await fetch("/api/models/recommended", { cache: "no-store" });
    if (res.ok) {
      const payload = await res.json();
      if (
        payload &&
        Array.isArray(payload.models) &&
        payload.models.length > 0
      ) {
        modelCatalog = payload.models
          .slice()
          .sort((a, b) => (a.priorityRank || 999) - (b.priorityRank || 999));
        // Automatically select the #1 highest-priority model for this machine's GPU/RAM
        selectedDownloadModelId = modelCatalog[0].id;
      }
      renderHardwareSummary(payload?.hardware || null);
    }
  } catch (err) {
    console.warn("Could not fetch recommended models/hardware:", err);
  }

  renderDownloadModelCards();
  updateDownloadFooterControls();
  downloadPageModal?.classList.remove("hidden");

  for (const m of modelCatalog) {
    await pollModelDownloadStatus(m);
  }

  renderDownloadModelCards();
  updateDownloadFooterControls();
}

function openPostDownloadGuideModal() {
  document.getElementById("postDownloadGuideModal")?.classList.remove("hidden");
}

function closePostDownloadGuideModal() {
  document.getElementById("postDownloadGuideModal")?.classList.add("hidden");
}

document
  .getElementById("closePostDownloadGuideModal")
  ?.addEventListener("click", closePostDownloadGuideModal);
document
  .getElementById("okPostDownloadGuideBtn")
  ?.addEventListener("click", closePostDownloadGuideModal);

function closeModelDownloadModal() {
  if ((availableModels || []).length === 0) {
    executeLogout();
    return;
  }
  downloadPageModal?.classList.add("hidden");
}

downloadDesktopBtn?.addEventListener("click", async () => {
  if (!(await requireInternetForProfileMenu())) return;
  openModelDownloadModal(false);
});
closeDownloadPageModal?.addEventListener("click", closeModelDownloadModal);
btnStartChatting?.addEventListener("click", closeModelDownloadModal);

btnDownloadSelectedModel?.addEventListener("click", async () => {
  if (downloadCompletedInModal || getActiveDownloadingModel()) return;
  const selected = modelCatalog.find((m) => m.id === selectedDownloadModelId);
  if (!selected) return;

  if (isModelInstalled(selected.fileName)) {
    const installedPath = getInstalledModelPath(selected.fileName);
    if (installedPath) {
      selectedModels[0] = installedPath;
      saveSelectedModels();
      renderModelSlots();
      await autoConfigureHardwareForModel(installedPath, { showToast: true });
    }
    downloadPageModal?.classList.add("hidden");
    return;
  }

  // Always show the model's License Agreement before downloading
  openModelLicenseModal(selected);
});
// download engines - modal ends here

// Open document picker
document.getElementById("attachDocument")?.addEventListener("click", () => {
  attachMenu.classList.add("hidden");

  documentFile.click();
});

// Open image picker
document.getElementById("attachImage")?.addEventListener("click", () => {
  attachMenu.classList.add("hidden");

  imageFile.click();
});

// Hide menu when clicking anywhere else
document.addEventListener("click", () => {
  attachMenu.classList.add("hidden");
});

documentFile?.addEventListener("change", () => {
  const files = Array.from(documentFile.files || []);

  if (!files.length) return;

  pendingDocuments.push(...files);

  renderPendingDocuments();

  // Allow selecting the same file again
  documentFile.value = "";
});

imageFile?.addEventListener("change", () => {
  const files = Array.from(imageFile.files || []);

  if (!files.length) return;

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
      body: formData,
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
      body: formData,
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
  const container = document.getElementById("pendingImages");

  container.innerHTML = "";

  pendingImages.forEach((file, index) => {
    const chip = document.createElement("div");

    chip.className = "pendingAttachmentChip";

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
  const container = document.getElementById("pendingDocuments");

  container.innerHTML = "";

  pendingDocuments.forEach((file, index) => {
    const chip = document.createElement("div");

    chip.className = "pendingAttachmentChip";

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

const incognitoToggle = document.getElementById("incognitoToggle");

incognitoToggle?.addEventListener("change", () => {
  incognitoMode = !incognitoToggle.checked;

  console.log("Save Chat History:", incognitoToggle.checked ? "ON" : "OFF");
  updateKnowledgeTogglesFromSaveHistory(incognitoToggle.checked);
});

const WorkpadButton = function (context) {
  const ui = $.summernote.ui;

  return ui
    .button({
      contents: `
            <img src="/images/getfromworkpad.png"
                 style="width:16px;height:20px;">
        `,
      tooltip: "Get from Workpad",
      click: function () {
        if (isListening) {
        } else {
        }
      },
    })
    .render();
};

const MicButton = function (context) {
  const ui = $.summernote.ui;

  return ui
    .button({
      contents: `
            <img id="voiceMicIcon"src="/images/mic.png"style="width:16px;height:20px;scale:.8;">
        `,

      tooltip: "Voice Input",

      click: function () {
        if (isListening) stopVoiceInput();
        else startVoiceInput();
      },
    })
    .render();
};

window.addEventListener("offline", () => {
  if (isListening) stopVoiceInput();

  alert("Voice input requires an Internet connection.");
});

function disableBrowserWritingAssistance(el) {
  if (!el) return;
  el.setAttribute("writingsuggestions", "false");
  try {
    el.writingSuggestions = "false";
  } catch { }
  el.setAttribute("spellcheck", "false");
  el.setAttribute("autocomplete", "off");
  el.setAttribute("autocorrect", "off");
  el.setAttribute("autocapitalize", "off");
  el.setAttribute("data-ms-editor", "false");
  el.setAttribute("data-gramm", "false");
  el.setAttribute("data-gramm_editor", "false");
  el.setAttribute("data-enable-grammarly", "false");
  el.setAttribute("data-lt-active", "false");
}

$(document).ready(function () {
  initializeKnowledgeToggles();

  $("#prompt").summernote({
    placeholder: "Type in your question here",
    tabsize: 2,
    fontFamily: "'Montserrat', sans-serif",
    height: 110,

    disableResizeEditor: true,

    buttons: { mic: MicButton, workpad: WorkpadButton },

    toolbar: [
      ["style", ["clear"]],
      ["font", ["bold", "italic", "underline", "strikethrough"]],
      ["color", ["color"]],
      ["para", ["ul", "ol", "paragraph"]],
      ["table", ["table"]],
      ["insert", ["link", "hr"]],
      ["view", ["codeview"]],
      ["workpad", ["workpad"]],
      ["voice", ["mic"]],
    ],
    callbacks: {
      onInit: function () {
        document
          .querySelectorAll("#summernote-wrapper .note-editable, #summernote-wrapper .note-codable")
          .forEach(disableBrowserWritingAssistance);
      },
      onKeydown: function (e) {
        // No model selected
        if (!selectedModels[0] && !selectedModels[1]) {
          e.preventDefault();
          e.stopPropagation();
          return false;
        }

        // Enter = Send
        if (e.key === "Enter" && !e.shiftKey) {
          e.preventDefault();

          $("#send").trigger("click");
        }
      },

      onPaste: function (e) {
        const clipboardData = e.originalEvent?.clipboardData || e.clipboardData;

        if (!clipboardData) {
          return;
        }

        const imageItems = Array.from(clipboardData.items || []).filter(
          (item) => item.kind === "file" && item.type.startsWith("image/"),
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

            const extension = blob.type.split("/")[1] || "png";

            const file = new File(
              [blob],
              `pasted-image-${Date.now()}-${index}.${extension}`,
              {
                type: blob.type,
                lastModified: Date.now(),
              },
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
            $(".note-editable img").remove();

            // Also make sure editor doesn't retain
            // an empty image paragraph.
            $(".note-editable p:empty").remove();
          }, 50);

          return false;
        }

        // ==========================================
        // NORMAL TEXT PASTE
        // ==========================================

        e.preventDefault();

        const text = clipboardData.getData("text/plain");

        if (text) {
          $("#prompt").summernote("insertText", text);
        }

        return false;
      },

      onChange: function () {
        updateVisionSupport();
      },
    },
  });

  $(".note-editable").css({
    "font-family": "'Montserrat', sans-serif",
    "font-size": "14px",
  });

  document
    .querySelectorAll("#summernote-wrapper .note-editable, #summernote-wrapper .note-codable")
    .forEach(disableBrowserWritingAssistance);

  $(document).on("beforeinput", ".note-editable", function (e) {
    if (!selectedModels[0] && !selectedModels[1]) {
      e.preventDefault();

      return false;
    }
  });

  $(".note-editable").on("keydown", function (e) {
    if (!selectedModels[0] && !selectedModels[1]) {
      e.preventDefault();
      return;
    }

    if (e.key === "Enter" && !e.shiftKey) {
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
  return $("#prompt").summernote("code");
};

window.clearSummernote = function () {
  $("#prompt").summernote("reset");
};

const STORAGE_KEY = "local_ai_hub";

async function requestJson(url, options = {}) {
  const response = await fetch(url, {
    headers: {
      "Content-Type": "application/json",
    },
    ...options,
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

  return conversation.map((item) => ({
    question: item.question || "",
    answer: item.answer || "",
    model: item.model,
    timestamp: item.timestamp || item.createdAt,
    responses: item.responses || undefined,
    documents: item.documents || [],
    images: item.images || [],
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
const outgoingKnowledgeToggle = document.getElementById(
  "outgoingKnowledgeToggle",
);
const incomingKnowledgeToggle = document.getElementById(
  "incomingKnowledgeToggle",
);

function updateKnowledgeTogglesFromSaveHistory(isSaveChatHistoryEnabled) {
  const outgoingLabel = outgoingKnowledgeToggle?.closest("label");
  const incomingLabel = incomingKnowledgeToggle?.closest("label");

  if (!isSaveChatHistoryEnabled) {
    if (outgoingKnowledgeToggle) {
      outgoingKnowledgeToggle.checked = false;
      outgoingKnowledgeToggle.disabled = true;
    }
    if (incomingKnowledgeToggle) {
      incomingKnowledgeToggle.checked = false;
      incomingKnowledgeToggle.disabled = true;
    }
    storeKnowledge = false;
    useKnowledgeContext = false;

    if (outgoingLabel) {
      outgoingLabel.style.opacity = "0.45";
      outgoingLabel.style.pointerEvents = "none";
      outgoingLabel.style.cursor = "not-allowed";
      outgoingLabel.style.backgroundColor = "#f1f5f9";
      outgoingLabel.title =
        "Shared Knowledge Base is frozen when Save Chat History is unchecked";
    }
    if (incomingLabel) {
      incomingLabel.style.opacity = "0.45";
      incomingLabel.style.pointerEvents = "none";
      incomingLabel.style.cursor = "not-allowed";
      incomingLabel.style.backgroundColor = "#f1f5f9";
      incomingLabel.title =
        "Shared Knowledge Base is frozen when Save Chat History is unchecked";
    }
  } else {
    if (outgoingKnowledgeToggle) {
      outgoingKnowledgeToggle.disabled = false;
      outgoingKnowledgeToggle.checked = true;
    }
    if (incomingKnowledgeToggle) {
      incomingKnowledgeToggle.disabled = false;
      incomingKnowledgeToggle.checked = true;
    }
    storeKnowledge = true;
    useKnowledgeContext = true;

    if (outgoingLabel) {
      outgoingLabel.style.opacity = "1";
      outgoingLabel.style.pointerEvents = "auto";
      outgoingLabel.style.cursor = "pointer";
      outgoingLabel.style.backgroundColor = "#ffffff";
      outgoingLabel.removeAttribute("title");
    }
    if (incomingLabel) {
      incomingLabel.style.opacity = "1";
      incomingLabel.style.pointerEvents = "auto";
      incomingLabel.style.cursor = "pointer";
      incomingLabel.style.backgroundColor = "#ffffff";
      incomingLabel.removeAttribute("title");
    }
  }
}

function initializeKnowledgeToggles() {
  const incognitoToggleEl = document.getElementById("incognitoToggle");

  if (outgoingKnowledgeToggle) {
    outgoingKnowledgeToggle.addEventListener("change", () => {
      if (!outgoingKnowledgeToggle.disabled) {
        storeKnowledge = outgoingKnowledgeToggle.checked;
      }
    });
  }

  if (incomingKnowledgeToggle) {
    incomingKnowledgeToggle.addEventListener("change", () => {
      if (!incomingKnowledgeToggle.disabled) {
        useKnowledgeContext = incomingKnowledgeToggle.checked;
      }
    });
  }

  const isSaveHistory = incognitoToggleEl ? incognitoToggleEl.checked : true;
  updateKnowledgeTogglesFromSaveHistory(isSaveHistory);
}

// -----------------------------------------------------
// STATE
// -----------------------------------------------------

let sessions = [];
let currentSessionId = null;

let availableModels = [];

let selectedModels = [null, null];

function saveSelectedModels() {
  localStorage.setItem("aiHubSelectedModels", JSON.stringify(selectedModels));
}

function loadSelectedModels() {
  try {
    const saved = localStorage.getItem("aiHubSelectedModels");

    if (saved) {
      const parsed = JSON.parse(saved);

      if (Array.isArray(parsed)) {
        selectedModels = [parsed[0] || null, parsed[1] || null];
      }
    }
  } catch (error) {
    console.error("Failed to restore selected models:", error);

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
  const existing = sessions.find((session) => session.isIncognito);

  if (existing) {
    currentSessionId = existing.id;
    return existing;
  }

  const session = createIncognitoSession();

  sessions = [session, ...sessions.filter((item) => !item.isIncognito)];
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

  sessions = sessions.filter((session) => !session.isIncognito);

  if (
    nextSessionId &&
    sessions.some((session) => session.id === nextSessionId)
  ) {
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
    window.SpeechRecognition || window.webkitSpeechRecognition;

  recognition = new SpeechRecognition();

  recognition.continuous = true;
  recognition.interimResults = true;
  recognition.lang = "en-US";
}

// -----------------------------------------------------
// SESSION HELPERS
// -----------------------------------------------------

function getCurrentSession() {
  return sessions.find((s) => s.id === currentSessionId);
}

function updateComposerPosition() {
  const composer = document.getElementById("chatComposer");

  const messages = document.getElementById("messages");

  const session = getCurrentSession();

  if (!composer || !messages) return;

  if (!session || session.messages.length === 0) {
    composer.classList.add("chatComposerCentered");

    messages.style.display = "none";
  } else {
    composer.classList.remove("chatComposerCentered");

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
        "Content-Type": "application/json",
      },
      body: JSON.stringify({ title: session.title || "Untitled Chat" }),
    });
  } catch (error) {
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
      const conversation = await requestJson(
        `/api/chat/session/${encodeURIComponent(session.id)}/messages`,
      );
      hydratedSessions.push({
        ...session,
        messages: normalizeConversationMessages(conversation),
      });
    }

    sessions = hydratedSessions;

    if (!sessions.length) {
      await createSession();
      return;
    }

    if (!currentSessionId || !sessions.some((s) => s.id === currentSessionId)) {
      currentSessionId = sessions[0].id;
    }

    renderSessions();
    renderChat();
  } catch (error) {
    console.error("Failed to load sessions", error);
    await createSession();
  }
}

async function createSession() {
  resetPendingAttachments();

  const session = {
    title: "",
    description: "",
    createdAt: new Date().toISOString(),
    updatedAt: new Date().toISOString(),
    messages: [],
  };

  try {
    const created = await requestJson("/api/chat/session", {
      method: "POST",
      body: JSON.stringify(session),
    });

    console.log("Created Session:", created);

    session.id = created.id;
    session.title = created.title || session.title;
    session.description = created.description || session.description || "";
    session.createdAt = created.createdAt || session.createdAt;
    session.updatedAt = created.updatedAt || session.updatedAt;
  } catch (error) {
    console.error("Failed to create session", error);
    return;
  }

  sessions = [session, ...sessions.filter((s) => s.id !== session.id)];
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
        method: "DELETE",
      },
    );

    if (!response.ok) {
      const errorText = await response.text();

      throw new Error(errorText || `Delete failed (${response.status}).`);
    }

    sessions = sessions.filter((s) => s.id !== id);

    if (!sessions.length) {
      await createSession();

      showSessionNotification("Session deleted successfully.");

      return;
    }

    if (currentSessionId === id) {
      currentSessionId = sessions[0].id;
    }

    renderSessions();
    renderChat();

    showSessionNotification("Session deleted successfully.");
  } catch (error) {
    console.error("Failed to delete session:", error);

    showSessionNotification("Failed to delete session.", true);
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

  if (isListening) return;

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

      if (current === "<p><br></p>") current = "";

      $("#prompt").summernote("code", current + finalTranscript);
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
    typeof dateString === "string" && dateString.includes("T")
      ? new Date(dateString)
      : new Date(Number(dateString));

  const year = date.getFullYear();

  const month = date.toLocaleString("en-US", {
    month: "short",
  });

  const day = String(date.getDate()).padStart(2, "0");

  const weekday = date.toLocaleString("en-US", {
    weekday: "short",
  });

  const time = date.toLocaleString("en-US", {
    hour: "numeric",
    minute: "2-digit",
    hour12: true,
  });

  return `${year} ${month} ${day} ${weekday} | ${time}`;
}

function formatMessageTimestamp(dateString) {
  const date = new Date(dateString);

  const year = date.getFullYear();

  const month = date.toLocaleString("en-US", {
    month: "short",
  });

  const day = String(date.getDate()).padStart(2, "0");

  const weekday = date.toLocaleString("en-US", {
    weekday: "short",
  });

  const time = date.toLocaleString("en-US", {
    hour: "numeric",
    minute: "2-digit",
    hour12: true,
  });

  return `${year} ${month} ${day} ${weekday} | ${time}`;
}

const filterBtn = document.getElementById("filterBtn");

filterBtn?.addEventListener("click", () => {
  sortDescending = !sortDescending;

  renderSessions();

  filterBtn.title = sortDescending ? "Newest First" : "Oldest First";
});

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
      hour12: true,
    })}`;

  document.getElementById("sessionTimestamp").textContent = formatted;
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

    return sortDescending ? dateB - dateA : dateA - dateB;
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
    .map((x) => x.trim())
    .filter((x) => x.length > 0);

  const visibleSessions = sessions.filter((session) => {
    if (session.isIncognito) {
      return true;
    }

    if (session.messages.length === 0) return false;

    // Searchable text
    const searchableText = [
      session.title,
      ...session.messages.map((m) => m.question || ""),
      ...session.messages.map((m) => m.answer || ""),
    ]
      .join(" ")
      .toLowerCase();

    // No search -> show all
    if (keywords.length === 0) return true;

    // Match ANY keyword
    return keywords.some((keyword) => searchableText.includes(keyword));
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
  visibleSessions.forEach((session) => {
    const div = document.createElement("div");

    div.className =
      "session" + (session.id === currentSessionId ? " active" : "");

    div.innerHTML = `
<div class="sessionContent">

    <div class="sessionText">
        <div class="sessionTitle">
            ${escapeHtml(session.title)}
        </div>

        <div class="sessionDate">
            ${session.messages.length > 0
        ? formatSessionDate(getSessionFirstMessageTime(session))
        : ""
      }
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

    div.addEventListener("click", (e) => {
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

    deleteBtn.addEventListener("click", (e) => {
      e.stopPropagation();

      showDeleteSessionConfirmation(session.id);
    });

    const exportBtn = div.querySelector(".exportSessionBtn");

    exportBtn.addEventListener("click", (e) => {
      e.stopPropagation();

      showExportSessionConfirmation(session.id);
    });

    // =====================================================
    // DELETE SESSION CONFIRMATION
    // =====================================================

    const deleteSessionConfirmModal = document.getElementById(
      "deleteSessionConfirmModal",
    );

    const confirmDeleteSessionBtn = document.getElementById(
      "confirmDeleteSessionBtn",
    );

    const cancelDeleteSessionBtn = document.getElementById(
      "cancelDeleteSessionBtn",
    );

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
                "Content-Type": "application/json",
              },
              body: JSON.stringify({
                title: session.title,
              }),
            });
          } catch (error) {
            console.error("Failed to rename session", error);
          }
        }

        renderSessions();
      }

      input.addEventListener("blur", saveTitle);

      input.addEventListener("keydown", (e) => {
        if (e.key === "Enter") input.blur();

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

  const hasScrollbar = sessionList.scrollHeight > sessionList.clientHeight;

  if (hasScrollbar) {
    // Move -10px to the right
    expander.style.transform = "translate(-10px, -50%)";
  } else {
    // Normal position
    expander.style.transform = "translateY(-50%)";
  }
}

// =====================================================
// TOAST NOTIFICATION
// =====================================================

function showSessionNotification(message, isError = false, durationMs = 3000) {
  document.querySelectorAll(".fileRepo-toast").forEach((el) => el.remove());

  const toast = document.createElement("div");

  toast.className = `fileRepo-toast ${isError ? "fileRepo-toast-error" : "fileRepo-toast-success"
    }`;

  const iconSvg = isError
    ? `<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="#ffffff" stroke-width="2.6" stroke-linecap="round" stroke-linejoin="round"><line x1="18" y1="6" x2="6" y2="18"></line><line x1="6" y1="6" x2="18" y2="18"></line></svg>`
    : `<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="#ffffff" stroke-width="2.6" stroke-linecap="round" stroke-linejoin="round"><polyline points="20 6 9 17 4 12"></polyline></svg>`;
  const iconBg = isError ? "#e5484d" : "#10b981";
  const barBg = isError ? "#e5484d" : "#10b981";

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
                ${iconSvg}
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
                            transition:width ${durationMs / 1000}s linear;
                         ">
                    </div>
                </div>
            </div>
        </div>
    `;

  document.body.appendChild(toast);

  let dismissed = false;
  const dismissToast = () => {
    if (dismissed) return;
    dismissed = true;
    clearTimeout(autoHideTimer);
    toast.classList.remove("fileRepo-toast-show");
    setTimeout(() => {
      toast.remove();
    }, 300);
  };

  toast.addEventListener("mouseenter", dismissToast);

  setTimeout(() => {
    toast.classList.add("fileRepo-toast-show");

    const bar = toast.querySelector(".fileRepo-toast-bar");

    if (bar) {
      bar.style.width = "0%";
    }
  }, 20);

  const autoHideTimer = setTimeout(dismissToast, durationMs);
}

// -----------------------------------------------------
// CHAT UI
// -----------------------------------------------------

function getModelColor(modelName) {
  // Get the model filename without its directory or extension.
  const modelKey = String(modelName || "Assistant")
    .split(/[\\/]/)
    .pop()
    .replace(/\.gguf$/i, "")
    .trim()
    .toLowerCase();

  // Generate a deterministic hash from the model name.
  let hash = 0;

  for (let i = 0; i < modelKey.length; i++) {
    hash = (hash * 31 + modelKey.charCodeAt(i)) >>> 0;
  }

  // Generate a stable, dynamic colour.
  const hue = hash % 360;

  return `hsl(${hue}, 55%, 38%)`;
}

function renderChat() {
  messagesContainer.innerHTML = "";

  const session = getCurrentSession();

  updateComposerPosition();

  if (!session) {
    return;
  }

  //hide session title
  // chatTitle.textContent =
  //     session.title;

  if (!session.messages.length) {
    emptyState.style.display = "block";

    messagesContainer.appendChild(emptyState);

    return;
  }

  emptyState.style.display = "none";

  session.messages.forEach((message) => {
    console.log("Loaded message:", message);

    // Handle comparison mode (multiple responses)
    if (
      message.responses &&
      Array.isArray(message.responses) &&
      message.responses.length > 0
    ) {
      renderComparisonMessageFromStorage(
        message.question,
        message.responses,
        message.timestamp,
        message.documents || [],
        message.images || [],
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
        message.images || [],
      );
    }
  });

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

  documents.forEach((doc) => {
    row.appendChild(createAttachmentChip(doc, "document"));
  });

  images.forEach((img) => {
    row.appendChild(createAttachmentChip(img, "image"));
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
  images = [],
) {
  const user = document.createElement("div");

  user.className = "userBubble";

  const formattedTime = formatMessageTimestamp(timestamp);

  const cleanQuestion = question
    .replace(/^<p>/i, "")
    .replace(/<\/p>$/i, "")
    .replace(/<p>/gi, "")
    .replace(/<\/p>/gi, "<br>")
    .replace(/(<br\s*\/?>)+$/i, "");

  let attachments = "";

  user.innerHTML = `${cleanQuestion}<div class="messageTimestamp">Asked ${displayModelName(modelName)} | ${formattedTime}</div>`;

  renderUserAttachments(documents, images, user);

  messagesContainer.appendChild(user);

  const card = document.createElement("div");

  card.className = "aiCard";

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

  messagesContainer.appendChild(card);

  const body = card.querySelector(".aiBody");
  body.classList.add("loading");

  return body;
}

function renderComparisonMessageFromStorage(
  question,
  responses,
  timestamp,
  documents = [],
  images = [],
) {
  const user = document.createElement("div");

  user.className = "userBubble";

  const formattedTime = formatMessageTimestamp(timestamp);

  const cleanQuestion = question
    .replace(/^<p>/i, "")
    .replace(/<\/p>$/i, "")
    .replace(/<p>/gi, "")
    .replace(/<\/p>/gi, "<br>")
    .replace(/(<br\s*\/?>)+$/i, "");

  const modelNames = responses
    .map((r) => displayModelName(r.model))
    .join(" & ");

  user.innerHTML = `${cleanQuestion}<div class="messageTimestamp">Asked ${modelNames} | ${formattedTime}</div>`;

  renderUserAttachments(documents, images, user);

  messagesContainer.appendChild(user);

  const wrapper = document.createElement("div");

  wrapper.className = "comparisonWrapper";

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

  messagesContainer.appendChild(wrapper);

  const modelAContent = wrapper.querySelector(".modelAContent");

  const modelBContent = wrapper.querySelector(".modelBContent");

  const modelAHeader = wrapper.querySelector(".modelA");

  const modelBHeader = wrapper.querySelector(".modelB");

  const modelATitle = wrapper.querySelector(".modelATitle");

  const modelBTitle = wrapper.querySelector(".modelBTitle");

  if (responses[0]) {
    modelATitle.textContent = responses[0].model || "Model A";

    modelAHeader.style.backgroundColor = getModelColor(responses[0].model);

    modelAHeader.style.color = "white";

    modelAContent.textContent = responses[0].answer || "";
  }

  if (responses[1]) {
    modelBTitle.textContent = responses[1].model || "Model B";

    modelBHeader.style.backgroundColor = getModelColor(responses[1].model);

    modelBHeader.style.color = "white";

    modelBContent.textContent = responses[1].answer || "";
  }

  return wrapper;
}

function renderComparisonMessage(
  question,
  timestamp,
  documents = [],
  images = [],
) {
  const user = document.createElement("div");

  user.className = "userBubble";

  const formattedTime = formatMessageTimestamp(timestamp);

  const cleanQuestion = question
    .replace(/^<p>/i, "")
    .replace(/<\/p>$/i, "")
    .replace(/<p>/gi, "")
    .replace(/<\/p>/gi, "<br>")
    .replace(/(<br\s*\/?>)+$/i, "");

  const modelNames = selectedModels
    .map((model) => displayModelName(model))
    .join(" & ");

  user.innerHTML = `${cleanQuestion}<div class="messageTimestamp">Asked ${modelNames} | ${formattedTime}</div>`;

  renderUserAttachments(documents, images, user);

  messagesContainer.appendChild(user);

  const wrapper = document.createElement("div");

  wrapper.className = "comparisonWrapper";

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

  messagesContainer.appendChild(wrapper);

  return {
    wrapper,

    status: wrapper.querySelector(".comparisonStatus"),

    cards: wrapper.querySelector(".comparisonCards"),

    modelA: wrapper.querySelector(".modelAContent"),

    modelB: wrapper.querySelector(".modelBContent"),

    modelAHeader: wrapper.querySelector(".modelA"),

    modelBHeader: wrapper.querySelector(".modelB"),
  };
}

function scrollToBottom() {
  messagesContainer.scrollTop = messagesContainer.scrollHeight;
}

messagesContainer.addEventListener("click", async (e) => {
  const button = e.target.closest(".removeAttachment");

  if (!button) return;

  const id = button.dataset.id;

  const type = button.dataset.type;

  const url =
    type === "document" ? `/api/documents/${id}` : `/api/images/${id}`;

  const response = await fetch(url, {
    method: "DELETE",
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

function formatAttachedOn(dateStr) {
  if (!dateStr) return "";
  const match = String(dateStr).trim().match(/^(\d{4})-(\d{2})-(\d{2})/);
  const months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
  if (match) {
    const monthIdx = parseInt(match[2], 10) - 1;
    const day = parseInt(match[3], 10);
    if (monthIdx >= 0 && monthIdx < 12) {
      return `${match[1]} ${months[monthIdx]} ${day}`;
    }
  }
  const parsed = new Date(dateStr);
  if (!Number.isNaN(parsed.getTime())) {
    return `${parsed.getFullYear()} ${months[parsed.getMonth()]} ${parsed.getDate()}`;
  }
  return String(dateStr);
}

function escapeHtml(text) {
  const div = document.createElement("div");

  div.textContent = text;

  return div.innerHTML;
}

// =====================================================
// SAVE SESSION TO VAULT MODAL LOGIC
// =====================================================

let vaultModalSessionId = null;
let vaultModalSelectedFolderId = 0;
let vaultModalSelectedFolderName = "";
let vaultModalItems = [];
let vaultModalRootItem = null;
let vaultModalSearchTerm = "";

function updateVaultSaveButtonState() {
  const confirmBtn = document.getElementById("confirmExportSessionBtn");
  if (!confirmBtn) return;
  const rootId = vaultModalRootItem ? vaultModalRootItem.id : 0;
  const hasFolderSelected = Boolean(
    vaultModalSelectedFolderId && vaultModalSelectedFolderId !== rootId,
  );
  confirmBtn.disabled = !hasFolderSelected;
}

function updateVaultModalBreadcrumb() {
  const titleEl = document.getElementById("vaultExportSessionTitle");
  const pathEl = document.getElementById("vaultExportSelectedPath");
  if (!pathEl) return;
  const title =
    (titleEl ? titleEl.textContent || titleEl.value || "" : "").trim() ||
    "Untitled";
  let fullPath = "";
  if (vaultModalSelectedFolderId && vaultModalSelectedFolderName) {
    fullPath = `Conversations / ${vaultModalSelectedFolderName} / ${title}`;
  } else {
    fullPath = `Conversations / ${title}`;
  }
  pathEl.textContent = fullPath;
  pathEl.title = fullPath;
}

async function loadVaultModalData() {
  const tbody = document.getElementById("vaultExportTableBody");
  if (!tbody) return;

  tbody.innerHTML = `<tr><td colspan="5" class="text-center py-6 text-slate-400">Loading Conversation Vault folders...</td></tr>`;

  try {
    const res = await fetch("/api/databank/items");
    if (!res.ok) throw new Error("Failed to load Data Bank items");
    vaultModalItems = await res.json();
  } catch (e) {
    console.error("Error fetching databank items for vault export:", e);
    tbody.innerHTML = `<tr><td colspan="5" class="text-center py-6 text-rose-500">Failed to load folders.</td></tr>`;
    return;
  }

  // Find Root item
  vaultModalRootItem = vaultModalItems.find(
    (x) =>
      x.parentId === 0 &&
      (x.name === "Sessions" || x.name === "Root") &&
      x.type === "Folder",
  );
  if (!vaultModalRootItem) {
    vaultModalRootItem = {
      id: 0,
      name: "Sessions",
      type: "Folder",
      parentId: 0,
      myRef: "",
      attachedBy: "System",
      attachedOn: "",
    };
  }

  const rootId = vaultModalRootItem.id;
  const childFolders = vaultModalItems.filter(
    (x) => x.parentId === rootId && x.type === "Folder",
  );
  childFolders.sort((a, b) => (b.id || 0) - (a.id || 0));

  // If a previously selected folder no longer exists, reset selection
  if (
    vaultModalSelectedFolderId &&
    !childFolders.some((f) => f.id === vaultModalSelectedFolderId)
  ) {
    vaultModalSelectedFolderId = 0;
    vaultModalSelectedFolderName = "";
  }

  updateVaultModalBreadcrumb();
  renderVaultModalTable();
  updateVaultSaveButtonState();

  if (childFolders.length === 0) {
    showSessionNotification(
      `<div style="display:flex;flex-direction:column;gap:6px;">
        <span>No folders found. Please create a folder to save your session.</span>
        <div>
        <div style="mb-2">
        <img src="/images/CreateNewFolderHint.png" alt="Create New Folder" style="max-width:180px;height:auto;border-radius:6px;border:1px solid #e2e8f0;background:#ffffff;padding:2px;" />
      </div>`,
      true,
      10000,
    );
  }
}

function renderVaultModalTable() {
  const tbody = document.getElementById("vaultExportTableBody");
  if (!tbody || !vaultModalRootItem) return;

  const rootId = vaultModalRootItem.id;
  const childFolders = vaultModalItems.filter(
    (x) => x.parentId === rootId && x.type === "Folder",
  );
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
  const terms = vaultModalSearchTerm
    .split("++")
    .map((t) => t.trim().toLowerCase())
    .filter(Boolean);
  const filteredFolders = childFolders.filter((folder) => {
    if (terms.length === 0) return true;
    const name = (folder.name || "").toLowerCase();
    const desc = (folder.myRef || "").toLowerCase();
    const creator = (folder.attachedBy || "").toLowerCase();
    return terms.some(
      (term) =>
        name.includes(term) || desc.includes(term) || creator.includes(term),
    );
  });

  let html = "";

  const rootColor =
    typeof getLevelColor === "function" ? getLevelColor(0) : "#475569";
  const rootBoxIcon =
    typeof fileRepoGetBoxIcon === "function"
      ? fileRepoGetBoxIcon("Folder", 0)
      : `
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
                    <span style="font-weight:500;color:#1e293b;">Conversations</span>
                </div>
            </td>
            <td><span style="font-weight:600;color:${rootColor};">Folder</span></td>
            <td><span style="font-weight:600;color:${rootColor};">${typeof formatFileSize === "function" ? formatFileSize(totalRootSize) : totalRootSize}</span></td>
            <td><span style="color:#475569;">${escapeHtml(vaultModalRootItem.attachedBy || "System")}</span></td>
            <td><span style="color:#475569;">-</span></td>
        </tr>
    `;

  // 2. Action row: "+ Create New Folder" directly under Sessions
  html += `
        <tr class="hover:bg-blue-50/50 cursor-pointer">
            <td colspan="5" style="padding: 8px 14px; border-right: none;" id="vaultOpenCreateFolderBtn">
                <div class="flex items-center gap-2 cursor-pointer text-[#1544a4] hover:text-[#0c2b64] font-medium text-xs" style="padding-left: 28px;">
                    <i class="material-icons text-[#1544a4]" style="font-size: 19px;">add_circle</i>
                    <span style="color:#1544a4;font-weight:500;font-size:12px;">Create New Folder</span>
                </div>
            </td>
        </tr>
    `;

  // 3. Child folder rows
  filteredFolders.forEach((folder) => {
    const folderSize = calculateFolderSize(folder.id);
    const isSelected = vaultModalSelectedFolderId === folder.id;
    const folderColor =
      typeof getLevelColor === "function" ? getLevelColor(1) : "#b517e0";
    const folderBoxIcon =
      typeof fileRepoGetBoxIcon === "function"
        ? fileRepoGetBoxIcon("Folder", 1)
        : `
            <div style="width:28px;height:28px;border-radius:6px;background-color:#f3e8ff;display:inline-flex;align-items:center;justify-content:center;flex-shrink:0;margin-right:8px;">
                <i class="material-icons" style="font-size:17px;color:#b517e0;">folder_open</i>
            </div>
        `;

    html += `
            <tr class="vault-folder-row cursor-pointer hover:bg-slate-50 transition-colors ${isSelected ? "vault-radio-selected" : ""}" data-folder-id="${folder.id}" data-folder-name="${escapeHtml(folder.name)}">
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
                <td><span style="color:#475569;">${escapeHtml(folder.attachedBy || "")}</span></td>
                <td><span style="color:#475569;">${escapeHtml(formatAttachedOn(folder.attachedOn))}</span></td>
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
        </tr>
    `;

  tbody.innerHTML = html;

  // Attach row click listeners ONLY to child folders (Sessions root is not selectable)
  tbody.querySelectorAll(".vault-folder-row").forEach((row) => {
    row.addEventListener("click", () => {
      const fId = parseInt(row.getAttribute("data-folder-id"), 10);
      const fName = row.getAttribute("data-folder-name") || "";
      vaultModalSelectedFolderId = fId;
      vaultModalSelectedFolderName = fName;
      tbody
        .querySelectorAll(".vault-folder-row")
        .forEach((r) => r.classList.remove("vault-radio-selected"));
      row.classList.add("vault-radio-selected");
      updateVaultModalBreadcrumb();
      updateVaultSaveButtonState();
    });
  });

  // Attach open create folder submodal button
  document
    .getElementById("vaultOpenCreateFolderBtn")
    ?.addEventListener("click", (e) => {
      e.stopPropagation();
      openVaultCreateFolderSubmodal();
    });

  updateVaultSaveButtonState();
}

function openVaultCreateFolderSubmodal() {
  const subModal = document.getElementById("vaultCreateFolderSubModal");
  const nameInput = document.getElementById("vaultNewFolderName");
  const descInput = document.getElementById("vaultNewFolderDesc");
  const createBtn = document.getElementById("vaultOpenCreateFolderBtn");
  const modalDialog =
    document
      .getElementById("exportSessionConfirmModal")
      ?.querySelector(".relative") ||
    document.getElementById("exportSessionConfirmModal")?.firstElementChild;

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
    descInput.classList.remove(
      "border-slate-300",
      "focus:border-blue-500",
      "focus:ring-blue-500",
    );
    descInput.classList.add(
      "border-red-500",
      "focus:border-red-500",
      "focus:ring-red-500",
    );
    if (descError) {
      descError.classList.remove("hidden");
    }
  } else {
    descInput.classList.remove("vault-input-error");
    descInput.classList.remove(
      "border-red-500",
      "focus:border-red-500",
      "focus:ring-red-500",
    );
    descInput.classList.add(
      "border-slate-300",
      "focus:border-blue-500",
      "focus:ring-blue-500",
    );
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

  const session =
    typeof sessions !== "undefined" && Array.isArray(sessions)
      ? sessions.find((s) => s.id === sessionId)
      : null;
  const titleEl = document.getElementById("vaultExportSessionTitle");
  const descInput = document.getElementById("vaultExportSessionDesc");
  const searchInput = document.getElementById("vaultExportSearch");
  const modal = document.getElementById("exportSessionConfirmModal");

  const sessionTitle = session
    ? session.title || "Untitled Session"
    : "Untitled Session";
  if (titleEl) {
    titleEl.textContent = sessionTitle;
    titleEl.title = sessionTitle;
  }
  if (descInput) {
    descInput.value = session && session.description ? session.description : "";
  }
  setVaultDescErrorState(false);
  if (searchInput) {
    searchInput.value = "";
  }

  closeVaultCreateFolderSubmodal();
  updateVaultModalBreadcrumb();
  updateVaultSaveButtonState();

  if (modal) {
    modal.classList.remove("hidden");
  }

  loadVaultModalData();
}

function closeExportSessionConfirmation() {
  vaultModalSessionId = null;
  vaultModalSelectedFolderId = 0;
  vaultModalSelectedFolderName = "";
  const modal = document.getElementById("exportSessionConfirmModal");
  if (modal) {
    modal.classList.add("hidden");
  }
  setVaultDescErrorState(false);
  closeVaultCreateFolderSubmodal();
  updateVaultSaveButtonState();
}

async function exportSessionById(
  sessionId,
  targetFolderId,
  title,
  description,
) {
  const session =
    typeof sessions !== "undefined" && Array.isArray(sessions)
      ? sessions.find((s) => s.id === sessionId)
      : null;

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
          description:
            description !== undefined ? description : session.description || "",
          userName: document.getElementById("userName")?.textContent?.trim() || "",
        }),
      },
    );

    if (!response.ok) {
      const errorText = await response.text();
      throw new Error(errorText || "Failed to move session.");
    }

    const result = await response.json();

    if (result.success) {
      if (session) {
        session.description = (
          description !== undefined ? description : session.description || ""
        ).trim();
      }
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
      confirmBtn.textContent = "Save Session";
      updateVaultSaveButtonState();
    }
  }
}

// Wire Save Session to Vault UI Events once DOM is ready or immediately
function initVaultExportModalEvents() {
  // Title input changes breadcrumb
  document
    .getElementById("vaultExportSessionTitle")
    ?.addEventListener("input", () => {
      updateVaultModalBreadcrumb();
    });

  // Search input filters table
  document
    .getElementById("vaultExportSearch")
    ?.addEventListener("input", (e) => {
      vaultModalSearchTerm = e.target.value;
      renderVaultModalTable();
    });

  // Description input events for validation and tooltip
  const descInput = document.getElementById("vaultExportSessionDesc");
  const descTooltip = document.getElementById("vaultExportDescTooltip");
  const descLabel = document.querySelector(
    'label[for="vaultExportSessionDesc"]',
  );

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
    descLabel.addEventListener("mouseenter", () =>
      descTooltip.classList.add("active"),
    );
    descLabel.addEventListener("mouseleave", () =>
      descTooltip.classList.remove("active"),
    );
  }

  // Close & Cancel buttons
  document
    .getElementById("cancelExportSessionBtn")
    ?.addEventListener("click", () => {
      closeExportSessionConfirmation();
    });

  document
    .getElementById("closeVaultExportModalBtn")
    ?.addEventListener("click", () => {
      closeExportSessionConfirmation();
    });

  // Create New Folder Submodal buttons
  document
    .getElementById("cancelVaultNewFolderBtn")
    ?.addEventListener("click", () => {
      closeVaultCreateFolderSubmodal();
    });

  document
    .getElementById("confirmVaultNewFolderBtn")
    ?.addEventListener("click", async () => {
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
            myRef: desc,
          }),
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
          updateVaultSaveButtonState();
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
  document
    .getElementById("confirmExportSessionBtn")
    ?.addEventListener("click", async () => {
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
      if (
        !vaultModalSelectedFolderId ||
        vaultModalSelectedFolderId === rootId
      ) {
        const childFolders = (vaultModalItems || []).filter(
          (x) => x.parentId === rootId && x.type === "Folder",
        );
        if (childFolders.length === 0) {
          alert(
            "Cannot save directly in the root Sessions folder. Please create a folder first using '+ Create New Folder'.",
          );
          openVaultCreateFolderSubmodal();
        } else {
          alert(
            "Cannot save directly in the root Sessions folder. Please select a subfolder.",
          );
        }
        return;
      }

      const sessionId = vaultModalSessionId;
      const titleEl = document.getElementById("vaultExportSessionTitle");
      const title = (
        titleEl ? titleEl.textContent || titleEl.value || "" : ""
      ).trim();
      const targetFolderId = vaultModalSelectedFolderId;

      await exportSessionById(sessionId, targetFolderId, title, desc);
    });

  updateVaultSaveButtonState();
}

if (document.readyState === "loading") {
  document.addEventListener("DOMContentLoaded", initVaultExportModalEvents);
} else {
  initVaultExportModalEvents();
}

// -----------------------------------------------------
// EVENTS
// -----------------------------------------------------

newSessionBtn.addEventListener("click", createSession);

exportSessionBtn?.addEventListener("click", async () => {
  if (!currentSessionId) {
    alert("Please select a session first.");
    return;
  }

  await exportSessionById(currentSessionId);
});

searchInput.addEventListener("input", renderSessions);

clearChatsBtn.addEventListener("click", async () => {
  if (!confirm("Delete all sessions?")) {
    return;
  }

  try {
    for (const session of [...sessions]) {
      await fetch(`/api/chat/session/${encodeURIComponent(session.id)}`, {
        method: "DELETE",
      });
    }
  } catch (error) {
    console.error("Failed to clear sessions", error);
  }

  sessions = [];
  currentSessionId = null;
  resetPendingAttachments();
  await createSession();
});

// -----------------------------------------------------
// INIT
// -----------------------------------------------------

void loadSessions();

// =====================================================
// PART 2 - ENGINE CONTROLS
// =====================================================

const enginePathInput = document.getElementById("enginePath");

const modelPathInput = document.getElementById("modelPath");

const portInput = document.getElementById("port");

const contextSizeInput = document.getElementById("contextSize");

const gpuLayersInput = document.getElementById("gpuLayers");

const saveEngineButton = document.getElementById("saveEngine");

const startEngineButton = document.getElementById("startEngine");

const stopEngineButton = document.getElementById("stopEngine");

const refreshModelsButton = document.getElementById("refreshModels");

const modelSelect = document.getElementById("model");

const engineStatus = document.getElementById("engineStatus");

const modelUrlInput = document.getElementById("modelUrl");

const modelFileNameInput = document.getElementById("modelFileName");

const downloadModelButton = document.getElementById("downloadModel");

const downloadStatus = document.getElementById("downloadStatus");

const systemPrompt = document.getElementById("systemPrompt");

// =====================================================
// STATUS HELPERS
// =====================================================

function setEngineStatus(text, isError = false) {
  engineStatus.textContent = text;

  engineStatus.style.color = isError ? "#dc2626" : "";
}

function setDownloadStatus(text, isError = false) {
  downloadStatus.textContent = text;

  downloadStatus.style.color = isError ? "#dc2626" : "";
}

// =====================================================
// CONFIG
// =====================================================

function getConfigFromForm() {
  return {
    enginePath: enginePathInput.value.trim(),

    modelPath: modelPathInput.value.trim(),

    port: Number(portInput.value || 8080),

    contextSize: Number(contextSizeInput.value || 4096),

    gpuLayers: Number(gpuLayersInput.value || 0),
  };
}

async function loadConfig() {
  const response = await fetch("/api/engine/config", {
    cache: "no-store",
  });

  const data = await response.json();

  const config = data.config;

  enginePathInput.value = config.enginePath || "";

  modelPathInput.value = config.modelPath || "";

  portInput.value = config.port || 8080;

  contextSizeInput.value = config.contextSize || 4096;

  gpuLayersInput.value = config.gpuLayers || 0;

  if (data.status?.running) {
    setEngineStatus(`Engine running on ${data.status.endpoint}`);
  } else {
    setEngineStatus("Engine stopped");
  }

  if (config.modelPath) {
    // activeModel.textContent =
    //     fileName(
    //         config.modelPath
    //     );
  }
}

async function saveConfig() {
  const response = await fetch("/api/engine/config", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    body: JSON.stringify(getConfigFromForm()),
  });

  const data = await response.json();

  if (!response.ok) {
    throw new Error(data.error || "Failed to save config.");
  }

  setEngineStatus("Configuration saved.");
}

// =====================================================
// ENGINE
// =====================================================

async function startEngine() {
  await saveConfig();

  setEngineStatus("Starting engine...");

  const response = await fetch("/api/engine/start", {
    method: "POST",
  });

  const data = await response.json();

  if (!response.ok) {
    throw new Error(data.error || "Failed to start engine.");
  }

  setEngineStatus(data.message || "Engine started.");
}

async function stopEngine() {
  const response = await fetch("/api/engine/stop", {
    method: "POST",
  });

  const data = await response.json();

  if (!response.ok) {
    throw new Error(data.error || "Failed to stop engine.");
  }

  setEngineStatus("Engine stopped.");
}

// =====================================================
// MODEL LOADING
// =====================================================

async function loadModels() {
  modelSelect.innerHTML = "";

  try {
    const response = await fetch("/api/models", {
      cache: "no-store",
    });

    const data = await response.json();

    if (!response.ok) {
      throw new Error(data.error || "Failed to load models.");
    }

    availableModels = data.models || [];
    loadSelectedModels();

    // Helper to match a model path against availableModels
    const findModelMatch = (path) => {
      if (!path) return null;
      const norm = (p) => (p || "").replace(/\\/g, "/").toLowerCase();
      const fileName = (p) => (p || "").split(/[\\/]/).pop().toLowerCase();
      return (
        availableModels.find((m) => norm(m.path) === norm(path)) ||
        availableModels.find((m) => fileName(m.path) === fileName(path)) ||
        null
      );
    };

    // Reconcile saved slots with available models
    for (let i = 0; i < 2; i++) {
      if (selectedModels[i]) {
        const match = findModelMatch(selectedModels[i]);
        selectedModels[i] = match ? match.path : null;
      }
    }

    // If slot 0 is not set or invalid, auto-select the first available model
    if (!selectedModels[0] && availableModels.length > 0) {
      selectedModels[0] = availableModels[0].path;
    }

    saveSelectedModels();

    availableModels.forEach((model) => {
      modelSelect.append(new Option(model.name, model.path));
    });

    renderModelSlots();

    setEngineStatus(`${availableModels.length} model(s) found`);
    if (availableModels.length === 0) {
      openModelDownloadModal(true);
    }
  } catch (err) {
    setEngineStatus(err.message, true);
  }
}

function updateModelSelectionState() {
  const noModelSelected = !selectedModels[0] && !selectedModels[1];

  const editor = document.querySelector(".note-editable");

  if (editor) {
    editor.setAttribute("contenteditable", noModelSelected ? "false" : "true");
    disableBrowserWritingAssistance(editor);

    editor.classList.toggle("model-selection-required", noModelSelected);
  }

  if (sendButton) {
    sendButton.disabled = noModelSelected;

    sendButton.style.opacity = noModelSelected ? "0.4" : "1";

    sendButton.style.cursor = noModelSelected ? "not-allowed" : "pointer";
  }
}

function renderModelSlots() {
  // Remove old dropdowns before rebuilding the model selectors
  document.querySelectorAll(".model-dropdown").forEach((menu) => {
    menu.remove();
  });

  modelSlots.innerHTML = "";

  for (let slot = 0; slot < 2; slot++) {
    const wrapper = document.createElement("div");
    wrapper.className = "relative";

    const button = document.createElement("button");
    button.type = "button";
    button.className = "model-chip flex items-center gap-2 px-2";

    const selectedPath = selectedModels[slot];

    const norm = (p) => (p || "").replace(/\\/g, "/").toLowerCase();

    const fileName = (p) => (p || "").split(/[\\/]/).pop().toLowerCase();

    const selectedModel =
      availableModels.find((x) => norm(x.path) === norm(selectedPath)) ||
      availableModels.find((x) => fileName(x.path) === fileName(selectedPath));

    button.innerHTML = `
            <span>
                ${selectedModel ? displayModelName(selectedModel.name) : "None"}
            </span>
            <span>▼</span>
        `;

    const menu = createModelDropdown(slot);

    // IMPORTANT: Put the dropdown outside the editor containers
    document.body.appendChild(menu);

    button.onclick = (e) => {
      e.stopPropagation();

      const wasOpen = !menu.classList.contains("hidden");

      document
        .querySelectorAll(".model-dropdown")
        .forEach((x) => x.classList.add("hidden"));

      if (wasOpen) return;

      const rect = button.getBoundingClientRect();

      // Position the dropdown independently of parent overflow
      menu.style.position = "fixed";
      menu.style.left = `${rect.left}px`;
      menu.style.width = "224px";
      menu.style.zIndex = "99999";

      menu.classList.remove("hidden");

      const spaceBelow = window.innerHeight - rect.bottom - 8;
      const spaceAbove = rect.top - 8;

      const useAbove = spaceBelow < 200 && spaceAbove > spaceBelow;

      const availableSpace = useAbove ? spaceAbove : spaceBelow;

      menu.style.maxHeight = `${Math.max(80, Math.min(280, availableSpace))}px`;

      // Measure after showing the dropdown
      const menuHeight = menu.offsetHeight;

      menu.style.top = useAbove
        ? `${Math.max(4, rect.top - menuHeight - 4)}px`
        : `${rect.bottom + 4}px`;
    };

    wrapper.appendChild(button);
    modelSlots.appendChild(wrapper);
  }

  updateModelSelectionState();
  updateVisionSupport();
}

function createModelDropdown(slot) {
  const menu = document.createElement("div");

  menu.className =
    "model-dropdown hidden fixed w-56 " +
    "bg-white border border-slate-200 rounded-lg shadow-lg";

  // =====================================================
  // NONE OPTION
  // =====================================================

  const noneButton = document.createElement("button");

  noneButton.type = "button";

  noneButton.className =
    "w-full px-4 py-2 text-left hover:bg-slate-100 flex justify-between";

  noneButton.innerHTML =
    selectedModels[slot] === null ? `<span>None ✓</span>` : `<span>None</span>`;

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

  const divider = document.createElement("hr");

  divider.className = "my-1";

  menu.appendChild(divider);

  // =====================================================
  // MODELS
  // =====================================================

  availableModels.forEach((model) => {
    const item = document.createElement("button");

    item.type = "button";

    item.className =
      "w-full px-4 py-2 text-left hover:bg-slate-100 flex justify-between";

    const other = selectedModels[slot === 0 ? 1 : 0];

    const norm = (p) => (p || "").replace(/\\/g, "/").toLowerCase();
    const fileName = (p) => (p || "").split(/[\\/]/).pop().toLowerCase();
    const isSelectedThisSlot =
      selectedModels[slot] &&
      (norm(selectedModels[slot]) === norm(model.path) ||
        fileName(selectedModels[slot]) === fileName(model.path));
    const isSelectedOtherSlot =
      other &&
      (norm(other) === norm(model.path) ||
        fileName(other) === fileName(model.path));

    // ---------------------------------------------
    // Current slot selected
    // ---------------------------------------------

    if (isSelectedThisSlot) {
      item.innerHTML = `<span>
                    ${displayModelName(model.name)} ✓
                 </span>`;

      item.disabled = true;

      item.classList.add("opacity-70", "cursor-default");
    }

    // ---------------------------------------------
    // Selected in other slot
    // ---------------------------------------------
    else if (isSelectedOtherSlot) {
      item.innerHTML = `<span>
                    ${displayModelName(model.name)}
                 </span>`;

      item.disabled = true;

      item.classList.add("opacity-40", "cursor-not-allowed");
    }

    // ---------------------------------------------
    // Available
    // ---------------------------------------------
    else {
      item.innerHTML = `<span>
                    ${displayModelName(model.name)}
                 </span>`;

      item.onclick = async (e) => {
        e.stopPropagation();

        selectedModels[slot] = model.path;

        saveSelectedModels();

        menu.classList.add("hidden");

        renderModelSlots();
        updateModelSelectionState();

        // Automatically detect dedicated GPU VRAM & system RAM and switch to optimal hardware mode (1st priority GPU)
        await autoConfigureHardwareForModel(model.path, { showToast: true });
      };
    }

    menu.appendChild(item);
  });

  // =====================================================
  // ADD NEW MODEL
  // =====================================================

  menu.appendChild(document.createElement("hr"));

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
    .forEach((x) => x.classList.add("hidden"));
});

// =====================================================
// DOWNLOAD MODEL
// =====================================================

async function downloadModel() {
  const url = modelUrlInput.value.trim();

  const fileNameValue = modelFileNameInput.value.trim();

  if (!url) {
    setDownloadStatus("Enter a model URL first.", true);

    return;
  }

  try {
    downloadModelButton.disabled = true;

    setDownloadStatus("Downloading...");

    const response = await fetch("/api/models/download", {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
      },
      body: JSON.stringify({
        url,
        fileName: fileNameValue,
      }),
    });

    const data = await response.json();

    if (!response.ok) {
      throw new Error(data.error || "Download failed.");
    }

    modelPathInput.value = data.model.path;

    selectedModel = data.model.path;

    setDownloadStatus(`Downloaded ${data.model.name}`);

    await loadModels();
  } catch (err) {
    setDownloadStatus(err.message, true);
  } finally {
    downloadModelButton.disabled = false;
  }
}

// =====================================================
// HELPERS
// =====================================================

function displayModelName(path) {
  const name = (path || "")
    .split(/[\\/]/)
    .pop()
    .replace(/\.gguf$/i, "");
  const lower = name.toLowerCase();

  if (lower.includes("llama-3.2-3b") && lower.includes("q8_0"))
    return "Llama 3.2 3B (Q8)";
  if (lower.includes("llama-3.2-3b") && lower.includes("q4_k_m"))
    return "Llama 3.2 3B (Q4)";
  if (lower.includes("qwen3.6-35b")) return "Qwen 3.6 35B-A3B";
  if (lower.includes("tinyllama")) return "TinyLlama 1.1B";

  // Keep the base model name and parameter size.
  const match = name.match(/^(.+?-\d+(?:\.\d+)?[BMK]?)/i);
  const displayName = match ? match[1] : name;

  // Capitalize the first letter.
  return displayName.charAt(0).toUpperCase() + displayName.slice(1);
}

// =====================================================
// EVENTS
// =====================================================

saveEngineButton?.addEventListener("click", async () => {
  try {
    await saveConfig();
  } catch (err) {
    setEngineStatus(err.message, true);
  }
});

startEngineButton?.addEventListener("click", async () => {
  try {
    await startEngine();
  } catch (err) {
    setEngineStatus(err.message, true);
  }
});

stopEngineButton?.addEventListener("click", async () => {
  try {
    await stopEngine();
  } catch (err) {
    setEngineStatus(err.message, true);
  }
});

refreshModelsButton?.addEventListener("click", loadModels);

downloadModelButton?.addEventListener("click", downloadModel);

modelSelect?.addEventListener("change", async () => {
  if (modelSelect.value) {
    selectedModels[0] = modelSelect.value;

    modelPathInput.value = modelSelect.value;

    activeModel.textContent = fileName(modelSelect.value);

    renderModelSlots();

    await autoConfigureHardwareForModel(modelSelect.value, { showToast: true });
  }
});

// =====================================================
// INIT ENGINE
// =====================================================

(async () => {
  try {
    await loadConfig();

    await loadModels();

    const initialModel = selectedModels[0] || selectedModels[1];
    if (initialModel) {
      await autoConfigureHardwareForModel(initialModel, { showToast: false });
    }
  } catch (err) {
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

let generationAbortController = null;

// Preserve the existing Send button icon and markup.
const sendButtonIdleHtml = sendButton?.innerHTML ?? "Send";

function setGenerating(value) {
  isGenerating = value;

  if (!sendButton) return;

  // Keep the button clickable so it can stop generation.
  sendButton.disabled = false;
  sendButton.innerHTML = value
    ? '<span aria-hidden="true" style="display:flex;align-items:center;justify-content:center;margin-bottom: 5px;font-size:16px;line-height:1;">■</span>'
    : sendButtonIdleHtml;

  sendButton.title = value ? "Stop response generation" : "Send message";
}

function stopGeneration() {
  if (!isGenerating || !generationAbortController) return;

  generationAbortController.abort();
}

// -----------------------------------------------------
// SSE PARSER
// -----------------------------------------------------

function parseSse(block) {
  const lines = block.split("\n");

  const eventLine = lines.find((x) => x.startsWith("event:"));

  const dataLine = lines.find((x) => x.startsWith("data:"));

  return {
    event: eventLine ? eventLine.slice(6).trim() : "message",

    data: dataLine ? JSON.parse(dataLine.slice(5).trim()) : {},
  };
}

// -----------------------------------------------------
// HISTORY TRIM
// -----------------------------------------------------

function trimForContext(messages) {
  const trimmed = messages.map((msg) => ({
    role: msg.role,

    content:
      msg.content.length > MAX_MESSAGE_CHARACTERS
        ? msg.content.slice(0, MAX_MESSAGE_CHARACTERS)
        : msg.content,
  }));

  const system = trimmed.filter((x) => x.role === "system");

  const history = trimmed.filter((x) => x.role !== "system");

  return [...system, ...history.slice(-MAX_HISTORY_MESSAGES)];
}

// -----------------------------------------------------
// STREAM CHAT
// -----------------------------------------------------

async function streamChat(payload, onToken) {
  const response = await fetch("/api/chat", {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    body: JSON.stringify(payload),
    signal: generationAbortController?.signal,
  });

  if (!response.ok) {
    let errorMsg = "Chat failed.";
    try {
      const error = await response.json();
      errorMsg = error.error || error.message || errorMsg;
    } catch {
      try {
        errorMsg = await response.text();
      } catch { }
    }

    throw new Error(errorMsg);
  }

  const reader = response.body.getReader();

  const decoder = new TextDecoder();

  let buffer = "";
  // let runningModel = null;

  while (true) {
    const { value, done } = await reader.read();

    if (done) {
      break;
    }

    buffer += decoder.decode(value, {
      stream: true,
    });

    const chunks = buffer.split("\n\n");

    buffer = chunks.pop() || "";

    for (const chunk of chunks) {
      const event = parseSse(chunk);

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

      if (event.event === "token") {
        onToken(event.data.content || "");
      }

      if (event.event === "error") {
        throw new Error(event.data.error || "Engine error.");
      }
    }
  }
}

async function generateAnswer(modelPath, payload) {
  let answer = "";

  await streamChat(
    {
      ...payload,
      modelPath,
    },

    (token) => {
      answer += token;
    },
  );

  return answer;
}

// -----------------------------------------------------
// SEND MESSAGE
// -----------------------------------------------------

async function sendMessage() {
  if (!selectedModels[0] && !selectedModels[1]) {
    return;
  }

  if (isGenerating) {
    return;
  }

  // const question = $('#prompt').summernote('code');

  // if (!question || question === '<p><br></p>') {
  //     return;
  // }

  const questionHtml = $("#prompt").summernote("code");

  if (!questionHtml || questionHtml === "<p><br></p>") {
    return;
  }

  const question = $("<div>").html(questionHtml).text().trim();

  if (!question) {
    return;
  }

  const models = selectedModels.filter(Boolean);

  if (models.length === 0) {
    alert("Select at least one model.");

    return;
  }

  $("#prompt").summernote("code", "");

  const session = getCurrentSession();

  if (!session) {
    return;
  }

  if (session.messages.length === 0) {
    const plainQuestion = $("<div>").html(question).text().trim();

    if (session.messages.length === 0) {
      session.title = "Generating...";

      renderSessions();

      try {
        const response = await fetch("/api/title", {
          method: "POST",
          headers: {
            "Content-Type": "application/json",
          },
          body: JSON.stringify({
            text: plainQuestion,
          }),
        });

        if (response.ok) {
          const data = await response.json();

          session.title = data.title || plainQuestion;
        } else {
          session.title = plainQuestion;
        }
      } catch {
        session.title = plainQuestion;
      }

      saveSessions();

      renderSessions();
    }
  }

  const activeModels =
    pendingImages.length > 0
      ? models.filter((path) => {
        const model = availableModels.find((m) => m.path === path);

        return model?.supportsVision === true;
      })
      : models;

  if (pendingImages.length > 0 && activeModels.length === 0) {
    alert("Please select a vision-capable model before sending images.");

    return;
  }

  const compareMode = activeModels.length === 2;

  $("#prompt").summernote("reset");

  let persistedUserMessage = null;

  if (!incognitoMode && !session.isIncognito) {
    try {
      persistedUserMessage = await requestJson(
        `/api/chat/session/${encodeURIComponent(session.id)}/user-message`,
        {
          method: "POST",
          body: JSON.stringify({
            content: question,
            sender: "user",
          }),
        },
      );
    } catch (error) {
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
        const hasVisionModel = selectedModels.some((path) => {
          const model = availableModels.find((m) => m.path === path);

          return model?.supportsVision === true;
        });

        if (!hasVisionModel) {
          alert("Please select a vision-capable model before sending images.");

          return;
        }
      }

      // ==========================================
      // UPLOAD ALL IMAGES
      // ==========================================

      if (pendingImages.length > 0) {
        uploadedImages = await uploadPendingImages(
          session.id,
          persistedUserMessage.id,
        );
      }

      // ==========================================
      // UPLOAD ALL DOCUMENTS
      // ==========================================

      if (pendingDocuments.length > 0) {
        uploadedDocuments = await uploadPendingDocuments(
          session.id,
          persistedUserMessage.id,
        );
      }
    }
  } catch (err) {
    alert("Attachment upload failed.");

    console.error(err);

    return;
  }

  const chatItem = {
    question,

    answer: "",

    timestamp: new Date().toISOString(),

    model: !compareMode ? displayModelName(activeModels[0]) : undefined,

    documents: uploadedDocuments,

    images: uploadedImages,
  };

  session.messages.push(chatItem);
  resetPendingAttachments();
  updateComposerPosition();

  renderSessions();

  let answerElement;
  let comparisonUI;

  if (compareMode) {
    comparisonUI = renderComparisonMessage(
      question,
      chatItem.timestamp,
      chatItem.documents,
      chatItem.images,
    );
    const modelA = displayModelName(activeModels[0]);

    const modelB = displayModelName(activeModels[1]);

    comparisonUI.modelAHeader.querySelector(".modelATitle").textContent =
      modelA;
    comparisonUI.modelBHeader.querySelector(".modelBTitle").textContent =
      modelB;

    comparisonUI.modelAHeader.style.backgroundColor = getModelColor(modelA);

    comparisonUI.modelBHeader.style.backgroundColor = getModelColor(modelB);

    comparisonUI.modelAHeader.style.color = "white";
    comparisonUI.modelBHeader.style.color = "white";
  } else {
    answerElement = renderMessage(
      question,
      "",
      displayModelName(activeModels[0]),
      chatItem.timestamp,
      chatItem.documents,
      chatItem.images,
    );
  }

  scrollToBottom();

  const history = [];

  session.messages.forEach((item) => {
    history.push({
      role: "user",
      content: item.question,
    });

    if (item.answer) {
      history.push({
        role: "assistant",
        content: item.answer,
      });
    } else if (item.responses && Array.isArray(item.responses)) {
      const combined = item.responses
        .map((r) => r.answer)

        .join("\n\n");

      history.push({
        role: "assistant",
        content: combined,
      });
    }
  });

  const payload = {
    messages: trimForContext([
      {
        role: "system",
        content: systemPrompt.value.trim(),
      },
      ...history,
    ]),

    temperature: 0.7,

    sessionId: session.id,

    imageIds: uploadedImages.map((img) => img.id),

    storeKnowledge: (incognitoToggle ? incognitoToggle.checked : !incognitoMode)
      ? storeKnowledge
      : false,
    useKnowledgeContext: (
      incognitoToggle ? incognitoToggle.checked : !incognitoMode
    )
      ? useKnowledgeContext
      : false,
  };

  //See my payload
  console.log("Sending chat payload to AI:", payload);

  let fullAnswer = "";

  generationAbortController = new AbortController();
  setGenerating(true);

  try {
    if (!compareMode) {
      const answer = await generateStreamingAnswer(
        activeModels[0],
        buildPayloadForModel(activeModels[0], payload),
        answerElement,
      );

      chatItem.answer = answer;

      if (!incognitoMode && !session.isIncognito && persistedUserMessage?.id) {
        try {
          await fetch(
            `/api/chat/session/${encodeURIComponent(session.id)}/ai-response`,
            {
              method: "POST",
              headers: {
                "Content-Type": "application/json",
              },
              body: JSON.stringify({
                userMessageId: persistedUserMessage.id,
                modelName: displayModelName(activeModels[0]),
                content: answer,
              }),
            },
          );
        } catch (error) {
          console.error("Failed to persist assistant response", error);
        }
      }

      renderSessions();
    } else {
      comparisonUI.status.textContent = "Both models are Thinking...";

      //         comparisonUI.status.innerHTML = `
      // <img src="/images/loading.gif"
      //      alt="Loading"
      //      class="loadingGif">
      //`;

      const promiseA = generateStreamingAnswer(
        models[0],
        buildPayloadForModel(models[0], payload),
        comparisonUI.modelA,
      );

      const promiseB = generateStreamingAnswer(
        models[1],
        buildPayloadForModel(models[1], payload),
        comparisonUI.modelB,
      );

      const [answerA, answerB] = await Promise.all([promiseA, promiseB]);

      comparisonUI.modelA.textContent = answerA;

      comparisonUI.modelB.textContent = answerB;

      comparisonUI.status.remove();

      comparisonUI.cards.classList.remove("hidden");

      scrollToBottom();

      chatItem.responses = [
        {
          model: displayModelName(activeModels[0]),
          answer: answerA,
        },
        {
          model: displayModelName(activeModels[1]),
          answer: answerB,
        },
      ];

      delete chatItem.answer;

      if (!incognitoMode && !session.isIncognito && persistedUserMessage?.id) {
        try {
          await fetch(
            `/api/chat/session/${encodeURIComponent(session.id)}/ai-response`,
            {
              method: "POST",
              headers: {
                "Content-Type": "application/json",
              },
              body: JSON.stringify({
                userMessageId: persistedUserMessage.id,
                modelName: displayModelName(activeModels[0]),
                content: answerA,
              }),
            },
          );

          await fetch(
            `/api/chat/session/${encodeURIComponent(session.id)}/ai-response`,
            {
              method: "POST",
              headers: {
                "Content-Type": "application/json",
              },
              body: JSON.stringify({
                userMessageId: persistedUserMessage.id,
                modelName: displayModelName(activeModels[1]),
                content: answerB,
              }),
            },
          );
        } catch (error) {
          console.error("Failed to persist comparison responses", error);
        }
      }
    }

    renderSessions();
  } catch (err) {
    if (!compareMode && answerElement) {
      answerElement.querySelector(".responseLoadingGif")?.remove();

      answerElement.querySelector(".responseContent").textContent = err.message;
    }

    console.error(err);
  } finally {
    setGenerating(false);
    generationAbortController = null;

    promptInput.focus();
  }
}

function buildPayloadForModel(modelPath, basePayload) {
  const model = availableModels.find((m) => m.path === modelPath);
  const includeImages = Boolean(
    basePayload.imageIds?.length && model?.supportsVision === true,
  );

  return {
    ...basePayload,
    imageIds: includeImages ? basePayload.imageIds : [],
  };
}

async function generateStreamingAnswer(modelPath, payload, outputElement) {
  let answer = "";

  outputElement.classList.add("streaming");

  try {
    await streamChat(
      {
        ...payload,
        modelPath,
      },
      (token) => {
        const gif = outputElement.querySelector(".loadingGif");
        if (gif) gif.remove();

        outputElement.classList.remove("loading");

        answer += token;
        outputElement.textContent = answer;

        scrollToBottom();
      },
    );
  } catch (error) {
    if (error.name !== "AbortError") {
      throw error;
    }

    // Stop gracefully and keep whatever was generated.
    const gif = outputElement.querySelector(".loadingGif");
    if (gif) gif.remove();

    outputElement.classList.remove("loading");

    if (!answer) {
      answer = "Generation stopped.";
    }

    outputElement.textContent = answer;
  } finally {
    outputElement.classList.remove("streaming");
    outputElement.classList.remove("loading");
  }

  return answer;
}

// -----------------------------------------------------
// SEND EVENTS
// -----------------------------------------------------

sendButton?.addEventListener("click", () => {
  if (isGenerating) {
    stopGeneration();
    return;
  }

  sendMessage();
});

promptInput?.addEventListener("keydown", (event) => {
  if (event.key === "Enter" && !event.shiftKey) {
    event.preventDefault();

    sendMessage();
  }
});

const expander = document.getElementById("composerExpander");

let isDragging = false;
let startY = 0;
let startHeight = 110;

expander?.addEventListener("mousedown", (e) => {
  const editor = document.querySelector(".note-editable");

  isDragging = true;

  startY = e.clientY;

  startHeight = editor.offsetHeight;

  e.preventDefault();
});

document.addEventListener("mousemove", (e) => {
  if (!isDragging) return;

  const editor = document.querySelector(".note-editable");

  const delta = startY - e.clientY;

  const newHeight = Math.max(110, Math.min(startHeight + delta, 500));

  editor.style.minHeight = `${newHeight}px`;

  editor.style.maxHeight = `${newHeight}px`;

  composerExpanded = newHeight > 200;
});

document.addEventListener("mouseup", () => {
  isDragging = false;
});

const sidebar = document.querySelector("aside");

const sidebarExpander = document.getElementById("sidebarExpander");

let resizingSidebar = false;

sidebarExpander?.addEventListener("mousedown", () => {
  resizingSidebar = true;
  document.body.style.userSelect = "none";
});

document.addEventListener("mousemove", (e) => {
  if (!resizingSidebar) return;

  const newWidth = Math.max(255, Math.min(e.clientX - 70, 890));

  sidebar.style.width = `${newWidth}px`;

  sidebar.style.minWidth = `${newWidth}px`;

  sidebar.style.maxWidth = `${newWidth}px`;
});

document.addEventListener("mouseup", () => {
  resizingSidebar = false;

  document.body.style.userSelect = "";
});

document.addEventListener("click", (e) => {
  const btn = e.target.closest(".expandResponseBtn");
  if (!btn) return;

  const card = btn.closest(".aiCard");

  const modal = document.getElementById("ExpandModal");

  const content = document.getElementById("comparisonExpandContent");

  content.innerHTML = "";

  // Single-column layout
  content.classList.remove("grid-cols-2");
  content.classList.add("grid-cols-1");

  const clone = card.cloneNode(true);

  clone.style.height = "100%";

  clone
    .querySelectorAll(".splitExpandBtn, .expandResponseBtn")
    .forEach((btn) => btn.remove());

  const header = clone.querySelector(".aiHeader");

  const closeBtn = document.createElement("button");

  closeBtn.className = "responseCloseBtn";

  closeBtn.innerHTML = `✕`;

  closeBtn.onclick = () => {
    document.getElementById("ExpandModal").classList.add("hidden");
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

document.getElementById("closeResponseModal")?.addEventListener("click", () => {
  document.getElementById("responseModal").classList.add("hidden");
});

document.addEventListener("click", (e) => {
  const btn = e.target.closest(".splitExpandBtn");

  if (!btn) return;

  const comparisonCards = btn.closest(".comparisonCards");

  if (!comparisonCards) return;

  const cards = comparisonCards.querySelectorAll(".aiCard");

  const modal = document.getElementById("ExpandModal");

  const content = document.getElementById("comparisonExpandContent");

  content.innerHTML = "";

  content.classList.remove("grid-cols-1");
  content.classList.add("grid-cols-2");

  cards.forEach((card) => {
    const clone = card.cloneNode(true);

    clone.style.height = "100%";

    // Remove all expand buttons in modal
    clone
      .querySelectorAll(".splitExpandBtn, .expandResponseBtn")
      .forEach((btn) => btn.remove());

    const closeBtn = document.createElement("button");

    closeBtn.className = "responseCloseBtn";

    closeBtn.innerHTML = ` ✕ `;

    closeBtn.onclick = () => {
      clone.remove();

      const remaining = content.querySelectorAll(".aiCard");

      if (remaining.length === 1) {
        content.classList.remove("grid-cols-2");
        content.classList.add("grid-cols-1");

        remaining[0].style.width = "100%";
      }

      if (remaining.length === 0) {
        modal.classList.add("hidden");
      }
    };

    clone.querySelector(".aiHeader").appendChild(closeBtn);

    const body = clone.querySelector(".aiBody");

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
    document.getElementById("ExpandModal").classList.add("hidden");

    expandModalMoveable.resetPosition();
  });

document.getElementById("halfExpandBackdrop").addEventListener("click", () => {
  document
    .querySelectorAll(".halfExpanded")
    .forEach((card) => card.classList.remove("halfExpanded"));

  document.getElementById("halfExpandBackdrop").classList.add("hidden");
});

// =====================================================
// END OF FILE
// =====================================================

var tabId = sessionStorage.getItem("tabId");
if (!tabId) {
  tabId =
    Math.random().toString(36).substring(2, 15) +
    Math.random().toString(36).substring(2, 15);
  sessionStorage.setItem("tabId", tabId);
}

let lastKeepalivePingTime = 0;
function sendKeepalivePing() {
  lastKeepalivePingTime = Date.now();
  fetch("/api/ping?tabId=" + encodeURIComponent(tabId), {
    method: "POST",
  }).catch(function () { });
}
sendKeepalivePing(); // Immediate ping on page load
setInterval(sendKeepalivePing, 5000);

// Ping immediately when user returns to tab or window gains focus
document.addEventListener("visibilitychange", function () {
  if (document.visibilityState === "visible") {
    sendKeepalivePing();
  }
});
window.addEventListener("focus", sendKeepalivePing);

// Ping on user interaction if more than 10s since last ping
function pingOnUserActivity() {
  if (Date.now() - lastKeepalivePingTime > 10000) {
    sendKeepalivePing();
  }
}
window.addEventListener("pointerdown", pingOnUserActivity, { passive: true });
window.addEventListener("keydown", pingOnUserActivity, { passive: true });

function sendDisconnectBeacon() {
  navigator.sendBeacon(
    "/api/client-disconnected?tabId=" + encodeURIComponent(tabId),
  );
}
window.addEventListener("pagehide", sendDisconnectBeacon);
window.addEventListener("beforeunload", sendDisconnectBeacon);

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

    const model = availableModels.find((x) => x.path === selectedPath);

    if (!model) {
      chip.classList.remove("noVision");

      // IMPORTANT: keep selector clickable
      chip.style.pointerEvents = "auto";
      chip.style.cursor = "pointer";

      return;
    }

    const unsupported = hasImage && !model.supportsVision;

    chip.classList.toggle("noVision", unsupported);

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

const expandModalMoveable = new ModalMoveable(
  "#expandModalWindow",
  "#expandModalHeader",
);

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

let isCheckingInternetForMenu = false;

async function checkInternetConnection() {
  if (typeof navigator !== "undefined" && navigator.onLine === false) {
    return false;
  }

  try {
    const controller = new AbortController();
    const timeoutId = setTimeout(() => controller.abort(), 3000);
    const response = await fetch("/api/network/status", {
      cache: "no-store",
      signal: controller.signal,
    });
    clearTimeout(timeoutId);
    if (!response.ok) return false;
    const data = await response.json();
    return Boolean(data && data.online);
  } catch {
    return false;
  }
}

async function requireInternetForProfileMenu() {
  desktopMenu?.classList.add("hidden");
  if (isCheckingInternetForMenu) return false;
  isCheckingInternetForMenu = true;
  try {
    const online = await checkInternetConnection();
    if (!online) {
      showSessionNotification(
        "No internet connection. Please connect to the internet and try again.",
        true,
      );
      return false;
    }
    return true;
  } finally {
    isCheckingInternetForMenu = false;
  }
}

async function openExternalMenuUrl(apiEndpoint, fallbackUrl) {
  if (!(await requireInternetForProfileMenu())) return;
  try {
    const response = await fetch(apiEndpoint);
    if (!response.ok) {
      window.open(fallbackUrl, "_blank", "noopener,noreferrer");
    }
  } catch (err) {
    console.error(`Failed to open ${fallbackUrl} via backend:`, err);
    window.open(fallbackUrl, "_blank", "noopener,noreferrer");
  }
}

const aboutUsMenuBtn = document.getElementById("aboutUsMenuBtn");
aboutUsMenuBtn?.addEventListener("click", () => {
  openExternalMenuUrl("/api/open-about", "https://develop.anzee.net/about.html");
});

const licenseMenuBtn = document.getElementById("licenseMenuBtn");
licenseMenuBtn?.addEventListener("click", () => {
  openExternalMenuUrl("/api/open-license", "http://develop.anzee.net/aaidk/license");
});

const qaMenuBtn = document.getElementById("qaMenuBtn");
qaMenuBtn?.addEventListener("click", () => {
  openExternalMenuUrl("/api/open-qa", "https://develop.anzee.net/aaidk/qa");
});

const privacyStatementBtn = document.getElementById("privacyStatementBtn");
privacyStatementBtn?.addEventListener("click", () => {
  openExternalMenuUrl("/api/open-privacy", "https://develop.anzee.net/aaidk/privacy");
});

const termsConditionsBtn = document.getElementById("termsConditionsBtn");
termsConditionsBtn?.addEventListener("click", () => {
  openExternalMenuUrl("/api/open-terms", "https://develop.anzee.net/aaidk/tc");
});

desktopMenu?.querySelectorAll("button.menu-item:not([id])").forEach((btn) => {
  btn.addEventListener("click", async () => {
    await requireInternetForProfileMenu();
  });
});

const contactUsBtn = document.getElementById("contactUsBtn");
contactUsBtn?.addEventListener("click", async () => {
  if (!(await requireInternetForProfileMenu())) return;

  console.log("Contact Us clicked");

  try {
    const response = await fetch("/api/open-support");

    console.log(response.status);

    const result = await response.text();

    console.log(result);

    if (!response.ok) {
      let msg = "Unable to open Support Portal.";
      try {
        const parsed = JSON.parse(result);
        if (parsed?.error) msg = parsed.error;
      } catch { }
      alert(msg);
      showSessionNotification(msg, true);
    }
  } catch (err) {
    console.error(err);

    alert("Unable to open Support Portal.");
    showSessionNotification("Unable to open Support Portal.", true);
  }
});

// =============================
// Customer Account Modal & Registration
// =============================

const customerAccountBtn = document.getElementById("customerAccountBtn");
const customerAccountModal = document.getElementById("customerAccountModal");
const closeCustomerAccountModal = document.getElementById(
  "closeCustomerAccountModal",
);
const customerAccountModalTitle = document.getElementById(
  "customerAccountModalTitle",
);
const customerAccountModalSubtitle = document.getElementById(
  "customerAccountModalSubtitle",
);

const customerAccountLoadingView = document.getElementById(
  "customerAccountLoadingView",
);
const customerAccountEmptyView = document.getElementById(
  "customerAccountEmptyView",
);
const customerAccountDetailsView = document.getElementById(
  "customerAccountDetailsView",
);
const customerAccountForm = document.getElementById("customerAccountForm");

const customerAccountEmptyAlert = document.getElementById(
  "customerAccountEmptyAlert",
);
const customerAccountDetailsAlert = document.getElementById(
  "customerAccountDetailsAlert",
);
const customerAccountList = document.getElementById("customerAccountList");
const customerAccountAlert = document.getElementById("customerAccountAlert");

const openCreateAccountFormBtn = document.getElementById(
  "openCreateAccountFormBtn",
);
const createAnotherAccountBtn = document.getElementById(
  "createAnotherAccountBtn",
);
const closeEmptyCustomerAccountBtn = document.getElementById(
  "closeEmptyCustomerAccountBtn",
);
const closeDetailsCustomerAccountBtn = document.getElementById(
  "closeDetailsCustomerAccountBtn",
);
const cancelCustomerAccountBtn = document.getElementById(
  "cancelCustomerAccountBtn",
);
const createCustomerAccountBtn = document.getElementById(
  "createCustomerAccountBtn",
);

let currentCustomerAccounts = [];
let currentCustomerPrefill = null;

const LAST_CUSTOMER_ACCOUNT_KEY = "anzee_last_customer_account_number";

function setCustomerAccountAlert(el, message, isError) {
  if (el) {
    el.textContent = "";
    el.className = "hidden";
  }
  if (!message) return;
  showSessionNotification(message, Boolean(isError));
}

function showCustomerAccountView(viewName) {
  customerAccountLoadingView?.classList.toggle(
    "hidden",
    viewName !== "loading",
  );
  customerAccountEmptyView?.classList.toggle("hidden", viewName !== "empty");
  customerAccountDetailsView?.classList.toggle(
    "hidden",
    viewName !== "details",
  );
  customerAccountForm?.classList.toggle("hidden", viewName !== "form");

  if (customerAccountModalTitle && customerAccountModalSubtitle) {
    if (viewName === "form") {
      customerAccountModalTitle.textContent = "Customer Account Registration";
      customerAccountModalSubtitle.textContent =
        "Register a new customer account and generate a unique Account Number";
    } else if (viewName === "details") {
      customerAccountModalTitle.textContent =
        currentCustomerAccounts.length > 1
          ? `Customer Accounts (${currentCustomerAccounts.length})`
          : "Customer Account";
      customerAccountModalSubtitle.textContent =
        currentCustomerAccounts.length > 1
          ? "Your registered customer accounts"
          : "Your registered customer account details";
    } else {
      customerAccountModalTitle.textContent = "Customer Account";
      customerAccountModalSubtitle.textContent =
        "Check or create your customer account";
    }
  }
}

function escapeCustomerAccountHtml(value) {
  return String(value ?? "")
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;")
    .replace(/'/g, "&#39;");
}

function formatCustomerAccountField(value) {
  return value && String(value).trim()
    ? escapeCustomerAccountHtml(String(value))
    : "—";
}

async function copyCustomerAccountNumber(accountNumberText, labelEl) {
  if (!accountNumberText || accountNumberText === "—") return;

  try {
    await navigator.clipboard.writeText(accountNumberText);
  } catch {
    const tempInput = document.createElement("input");
    tempInput.value = accountNumberText;
    document.body.appendChild(tempInput);
    tempInput.select();
    document.execCommand("copy");
    document.body.removeChild(tempInput);
  }

  if (labelEl) {
    labelEl.textContent = "Copied!";
    setTimeout(() => {
      labelEl.textContent = "Copy";
    }, 1500);
  }
}

function populateCustomerAccountDetails(accounts) {
  if (!customerAccountList) return;
  const list = Array.isArray(accounts) ? accounts : accounts ? [accounts] : [];
  customerAccountList.innerHTML = "";

  list.forEach((account, index) => {
    let formattedDate = "—";
    if (account.createdAt) {
      const parsed = new Date(account.createdAt);
      formattedDate = Number.isNaN(parsed.getTime())
        ? String(account.createdAt)
        : parsed.toLocaleString();
    }

    const hasSeparateAddress = Boolean(
      (account.country && String(account.country).trim()) ||
      (account.postalCode && String(account.postalCode).trim()) ||
      (account.street1 && String(account.street1).trim()) ||
      (account.city && String(account.city).trim()),
    );
    const hasState = Boolean(account.state && String(account.state).trim());
    const fullStateName = (() => {
      const raw = String(account.state || "").trim();
      if (!raw || !caStateInput) return raw;
      const opt = Array.from(caStateInput.options).find(
        (o) => o.value && o.value.toLowerCase() === raw.toLowerCase(),
      );
      return opt ? opt.textContent.trim() : raw;
    })();
    const walletBalanceNum = Number(account.walletBalance || 0);
    const walletBalanceFormatted = `$${walletBalanceNum.toFixed(2)} USD`;
    const card = document.createElement("div");
    card.className =
      "border border-slate-200 rounded-xl p-4 space-y-3 bg-white shadow-sm";
    card.innerHTML = `
      <div class="bg-blue-50/70 border border-blue-200/80 rounded-xl p-3.5 flex flex-wrap items-center justify-between gap-3">
        <div>
          <div class="text-[11px] uppercase tracking-wider font-semibold text-blue-700">
            ${list.length > 1 ? `Account #${index + 1} — ` : ""}Account Number
          </div>
          <div class="flex flex-wrap items-center gap-2 mt-0.5">
            <div class="text-base font-bold text-slate-900 font-mono">${formatCustomerAccountField(account.accountNumber)}</div>
            <button type="button" data-copy-account="${escapeCustomerAccountHtml(account.accountNumber || "")}" title="Copy Account Number"
              class="inline-flex items-center gap-1 px-2 py-1 text-[11px] font-medium text-blue-800 bg-white hover:bg-blue-100 border border-blue-200 rounded-md cursor-pointer transition-colors">
              <span class="material-symbols-outlined text-[14px]">content_copy</span>
              <span data-copy-label>Copy</span>
            </button>
            <button type="button" data-fill-wallet="${escapeCustomerAccountHtml(account.accountNumber || "")}" title="Fill the Wallet"
              class="inline-flex items-center gap-1 px-2.5 py-1 text-[11px] font-semibold text-white bg-emerald-700 hover:bg-emerald-600 rounded-md cursor-pointer transition-colors">
              <span class="material-symbols-outlined text-[14px]">account_balance_wallet</span>
              <span>Fill the Wallet</span>
            </button>
            <button type="button" data-wallet-history="${escapeCustomerAccountHtml(account.accountNumber || "")}" title="Transaction History"
              class="inline-flex items-center gap-1 px-2.5 py-1 text-[11px] font-medium text-slate-700 bg-white hover:bg-slate-100 border border-slate-300 rounded-md cursor-pointer transition-colors">
              <span class="material-symbols-outlined text-[14px]">receipt_long</span>
              <span>History</span>
            </button>
          </div>
        </div>
        <div class="text-right space-y-1">
          <div>
            <div class="text-[11px] uppercase tracking-wider font-semibold text-emerald-700">Wallet Balance</div>
            <div class="text-sm font-bold text-emerald-800">${escapeCustomerAccountHtml(walletBalanceFormatted)}</div>
          </div>
          <div>
            <div class="text-[11px] uppercase tracking-wider font-semibold text-slate-500">Created At</div>
            <div class="text-xs font-medium text-slate-700">${escapeCustomerAccountHtml(formattedDate)}</div>
          </div>
        </div>
      </div>

      <div class="grid grid-cols-1 md:grid-cols-2 gap-3 text-xs">
        <div class="bg-slate-50 border border-slate-200 rounded-lg p-3">
          <div class="text-slate-500 font-medium mb-1">Customer Name</div>
          <div class="text-sm font-semibold text-slate-900">${formatCustomerAccountField(account.customerName)}</div>
        </div>
        <div class="bg-slate-50 border border-slate-200 rounded-lg p-3">
          <div class="text-slate-500 font-medium mb-1">Company Name</div>
          <div class="text-sm font-semibold text-slate-900">${formatCustomerAccountField(account.companyName)}</div>
        </div>
        <div class="bg-slate-50 border border-slate-200 rounded-lg p-3">
          <div class="text-slate-500 font-medium mb-1">Email</div>
          <div class="text-sm font-medium text-slate-800 break-all">${formatCustomerAccountField(account.email)}</div>
        </div>
        <div class="bg-slate-50 border border-slate-200 rounded-lg p-3">
          <div class="text-slate-500 font-medium mb-1">Phone</div>
          <div class="text-sm font-medium text-slate-800">${formatCustomerAccountField(account.phone)}</div>
        </div>
        <div class="bg-slate-50 border border-slate-200 rounded-lg p-3 md:col-span-2">
          <div class="text-slate-500 font-medium mb-1">Industry</div>
          <div class="text-sm font-medium text-slate-800">${formatCustomerAccountField(account.industry)}</div>
        </div>
        ${hasSeparateAddress
        ? `
        <div class="bg-slate-50 border border-slate-200 rounded-lg p-3">
          <div class="text-slate-500 font-medium mb-1">Address Country</div>
          <div class="text-sm font-medium text-slate-800">${formatCustomerAccountField(account.country)}</div>
        </div>
        <div class="bg-slate-50 border border-slate-200 rounded-lg p-3">
          <div class="text-slate-500 font-medium mb-1">Postal Code (Zip)</div>
          <div class="text-sm font-medium text-slate-800">${formatCustomerAccountField(account.postalCode)}</div>
        </div>
        ${hasState
          ? `
        <div class="bg-slate-50 border border-slate-200 rounded-lg p-3">
          <div class="text-slate-500 font-medium mb-1">State</div>
          <div class="text-sm font-medium text-slate-800">${formatCustomerAccountField(fullStateName)}</div>
        </div>`
          : ""
        }
        <div class="bg-slate-50 border border-slate-200 rounded-lg p-3">
          <div class="text-slate-500 font-medium mb-1">Street Line 1</div>
          <div class="text-sm font-medium text-slate-800">${formatCustomerAccountField(account.street1)}</div>
        </div>
        <div class="bg-slate-50 border border-slate-200 rounded-lg p-3">
          <div class="text-slate-500 font-medium mb-1">Street Line 2</div>
          <div class="text-sm font-medium text-slate-800">${formatCustomerAccountField(account.street2)}</div>
        </div>
        <div class="bg-slate-50 border border-slate-200 rounded-lg p-3 md:col-span-2">
          <div class="text-slate-500 font-medium mb-1">City</div>
          <div class="text-sm font-medium text-slate-800">${formatCustomerAccountField(account.city)}</div>
        </div>`
        : `
        <div class="bg-slate-50 border border-slate-200 rounded-lg p-3 md:col-span-2">
          <div class="text-slate-500 font-medium mb-1">Address</div>
          <div class="text-sm font-medium text-slate-800 whitespace-pre-wrap">${formatCustomerAccountField(account.address)}</div>
        </div>`
      }
        <div class="bg-slate-50 border border-slate-200 rounded-lg p-3 md:col-span-2">
          <div class="text-slate-500 font-medium mb-1">Notes</div>
          <div class="text-sm font-medium text-slate-800 whitespace-pre-wrap">${formatCustomerAccountField(account.notes)}</div>
        </div>
      </div>
    `;

    const copyBtn = card.querySelector("[data-copy-account]");
    const copyLabel = card.querySelector("[data-copy-label]");
    copyBtn?.addEventListener("click", () => {
      copyCustomerAccountNumber(account.accountNumber || "", copyLabel);
    });

    const fillWalletBtn = card.querySelector("[data-fill-wallet]");
    fillWalletBtn?.addEventListener("click", () => {
      openWalletFillModal(account);
    });

    const historyBtn = card.querySelector("[data-wallet-history]");
    historyBtn?.addEventListener("click", () => {
      openWalletHistoryModal(account);
    });

    customerAccountList.appendChild(card);
  });
}

async function openCustomerAccountModal() {
  if (!(await requireInternetForProfileMenu())) return;
  setCustomerAccountAlert(customerAccountEmptyAlert, "");
  setCustomerAccountAlert(customerAccountDetailsAlert, "");
  setCustomerAccountAlert(customerAccountAlert, "");
  showCustomerAccountView("loading");
  customerAccountModal?.classList.remove("hidden");

  try {
    const savedAccountNumber =
      localStorage.getItem(LAST_CUSTOMER_ACCOUNT_KEY) || "";
    const url = savedAccountNumber
      ? `/api/customer-accounts/current?accountNumber=${encodeURIComponent(savedAccountNumber)}`
      : "/api/customer-accounts/current";

    const response = await fetch(url);
    const data = await response.json().catch(() => ({}));
    if (data.prefill) {
      currentCustomerPrefill = data.prefill;
    }

    if (!response.ok || !data.success) {
      showCustomerAccountView("empty");
      setCustomerAccountAlert(
        customerAccountEmptyAlert,
        data.error ||
        `Unable to check customer account (HTTP ${response.status}).`,
        true,
      );
      return;
    }

    const accounts = Array.isArray(data.accounts)
      ? data.accounts
      : data.account
        ? [data.account]
        : [];

    if (data.exists && accounts.length > 0) {
      currentCustomerAccounts = accounts;
      populateCustomerAccountDetails(accounts);
      showCustomerAccountView("details");
    } else {
      currentCustomerAccounts = [];
      showCustomerAccountView("empty");
    }
  } catch (err) {
    console.error("Failed to load current customer account:", err);
    showCustomerAccountView("empty");
    setCustomerAccountAlert(
      customerAccountEmptyAlert,
      "Unable to reach the server to check your customer account.",
      true,
    );
  }
}

const caIndustryInput = document.getElementById("caIndustry");
const caCountryInput = document.getElementById("caCountry");
const caPostalCodeInput = document.getElementById("caPostalCode");
const caStateContainer = document.getElementById("caStateContainer");
const caStateInput = document.getElementById("caState");
const caCityInput = document.getElementById("caCity");

function isUsaCountry(countryValue) {
  const c = (countryValue || "").trim().toLowerCase();
  return (
    c === "us" ||
    c === "usa" ||
    c === "u.s." ||
    c === "u.s.a." ||
    c === "united states" ||
    c === "united states of america"
  );
}

function updateCaStateVisibility() {
  const showState = isUsaCountry(caCountryInput?.value);
  caStateContainer?.classList.toggle("hidden", !showState);
  if (!showState && caStateInput) {
    caStateInput.value = "";
  }
  return showState;
}

async function tryAutoFillUsCityStateFromZip() {
  const isUs = updateCaStateVisibility();
  const zip = (caPostalCodeInput?.value || "").trim();
  if (!isUs || !/^\d{5}$/.test(zip)) return;

  try {
    const res = await fetch(`https://api.zippopotam.us/us/${zip}`);
    if (!res.ok) return;
    const data = await res.json();
    const place = Array.isArray(data?.places) ? data.places[0] : null;
    if (!place) return;
    if (caCityInput && place["place name"]) {
      caCityInput.value = place["place name"];
    }
    if (caStateInput) {
      const stateAbbr = place["state abbreviation"] || "";
      const stateFull = place.state || "";
      if (stateAbbr && Array.from(caStateInput.options).some((o) => o.value === stateAbbr)) {
        caStateInput.value = stateAbbr;
      } else if (stateFull) {
        const match = Array.from(caStateInput.options).find(
          (o) => o.textContent.trim().toLowerCase() === stateFull.toLowerCase(),
        );
        if (match) caStateInput.value = match.value;
      }
    }
  } catch {
    // Ignore network/lookup errors
  }
}

caCountryInput?.addEventListener("input", () => {
  if (updateCaStateVisibility() && /^\d{5}$/.test((caPostalCodeInput?.value || "").trim())) {
    tryAutoFillUsCityStateFromZip();
  }
});
caCountryInput?.addEventListener("change", tryAutoFillUsCityStateFromZip);
caPostalCodeInput?.addEventListener("input", () => {
  if (/^\d{5}$/.test(caPostalCodeInput.value.trim())) {
    tryAutoFillUsCityStateFromZip();
  }
});
caPostalCodeInput?.addEventListener("blur", tryAutoFillUsCityStateFromZip);

function openCustomerAccountFormView() {
  setCustomerAccountAlert(customerAccountAlert, "");
  customerAccountForm?.reset();
  if (currentCustomerPrefill) {
    const setVal = (id, val) => {
      const el = document.getElementById(id);
      if (el && val) el.value = val;
    };
    setVal("caCompanyName", currentCustomerPrefill.companyName);
    setVal("caEmail", currentCustomerPrefill.email);
    setVal("caPhone", currentCustomerPrefill.phone);
    if (caCountryInput && currentCustomerPrefill.country) {
      const countryVal = currentCustomerPrefill.country.trim();
      const exists = Array.from(caCountryInput.options).some(
        (o) => o.value.toLowerCase() === countryVal.toLowerCase(),
      );
      if (!exists) {
        const opt = document.createElement("option");
        opt.value = countryVal;
        opt.textContent = countryVal;
        caCountryInput.appendChild(opt);
      }
      const matchedOpt = Array.from(caCountryInput.options).find(
        (o) => o.value.toLowerCase() === countryVal.toLowerCase(),
      );
      if (matchedOpt) caCountryInput.value = matchedOpt.value;
    }
    setVal("caPostalCode", currentCustomerPrefill.postalCode);
    if (caStateInput && currentCustomerPrefill.state) {
      const stVal = currentCustomerPrefill.state.trim();
      const byVal = Array.from(caStateInput.options).find(
        (o) => o.value.toLowerCase() === stVal.toLowerCase(),
      );
      const byText = Array.from(caStateInput.options).find(
        (o) => o.textContent.trim().toLowerCase() === stVal.toLowerCase(),
      );
      if (byVal) caStateInput.value = byVal.value;
      else if (byText) caStateInput.value = byText.value;
    }
    setVal("caCity", currentCustomerPrefill.city);
    setVal("caStreet1", currentCustomerPrefill.street1);
    setVal("caStreet2", currentCustomerPrefill.street2);
  }
  updateCaStateVisibility();
  showCustomerAccountView("form");
  document.getElementById("caCompanyName")?.focus();
}

function hideCustomerAccountModal() {
  customerAccountModal?.classList.add("hidden");
}

customerAccountBtn?.addEventListener("click", openCustomerAccountModal);
openCreateAccountFormBtn?.addEventListener(
  "click",
  openCustomerAccountFormView,
);
createAnotherAccountBtn?.addEventListener("click", openCustomerAccountFormView);
closeCustomerAccountModal?.addEventListener("click", hideCustomerAccountModal);
closeEmptyCustomerAccountBtn?.addEventListener(
  "click",
  hideCustomerAccountModal,
);
closeDetailsCustomerAccountBtn?.addEventListener(
  "click",
  hideCustomerAccountModal,
);
cancelCustomerAccountBtn?.addEventListener("click", () => {
  setCustomerAccountAlert(customerAccountAlert, "");
  showCustomerAccountView(
    currentCustomerAccounts.length > 0 ? "details" : "empty",
  );
});

customerAccountModal?.addEventListener("click", (e) => {
  if (e.target === customerAccountModal) {
    hideCustomerAccountModal();
  }
});

customerAccountForm?.addEventListener("submit", async (e) => {
  e.preventDefault();
  setCustomerAccountAlert(customerAccountAlert, "");

  const companyName = document.getElementById("caCompanyName")?.value.trim() || "";
  const industry = caIndustryInput?.value.trim() || "";
  const country = caCountryInput?.value.trim() || "";
  const state = (() => {
    if (!isUsaCountry(country) || !caStateInput || !caStateInput.value) return "";
    const selectedOpt = caStateInput.options[caStateInput.selectedIndex];
    return (selectedOpt?.textContent || caStateInput.value).trim();
  })();
  const postalCode = caPostalCodeInput?.value.trim() || "";
  const street1 = document.getElementById("caStreet1")?.value.trim() || "";
  const street2 = document.getElementById("caStreet2")?.value.trim() || "";
  const city = caCityInput?.value.trim() || "";
  const addressParts = [street1, street2, city, state, postalCode, country].filter(Boolean);

  const payload = {
    customerName: currentCustomerPrefill?.customerName || companyName,
    companyName,
    email: document.getElementById("caEmail")?.value.trim() || "",
    phone: document.getElementById("caPhone")?.value.trim() || "",
    accountType: "Standard",
    industry,
    region: country,
    country,
    postalCode,
    state,
    street1,
    street2,
    city,
    address: addressParts.join(", "),
    notes: document.getElementById("caNotes")?.value.trim() || "",
  };

  if (!payload.companyName) {
    setCustomerAccountAlert(
      customerAccountAlert,
      "Company Name is required.",
      true,
    );
    document.getElementById("caCompanyName")?.focus();
    return;
  }
  if (!payload.email) {
    setCustomerAccountAlert(customerAccountAlert, "Email is required.", true);
    document.getElementById("caEmail")?.focus();
    return;
  }
  const emailRegex = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
  if (!emailRegex.test(payload.email)) {
    setCustomerAccountAlert(
      customerAccountAlert,
      "Please enter a valid Email address.",
      true,
    );
    document.getElementById("caEmail")?.focus();
    return;
  }

  if (createCustomerAccountBtn) {
    createCustomerAccountBtn.disabled = true;
    createCustomerAccountBtn.textContent = "Creating...";
  }

  try {
    const response = await fetch("/api/customer-accounts", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(payload),
    });

    const data = await response.json().catch(() => ({}));
    if (!response.ok || !data.success) {
      setCustomerAccountAlert(
        customerAccountAlert,
        data.error ||
        `Failed to create customer account (HTTP ${response.status}).`,
        true,
      );
      return;
    }

    if (data.accountNumber) {
      localStorage.setItem(LAST_CUSTOMER_ACCOUNT_KEY, data.accountNumber);
    }

    customerAccountForm.reset();
    const createdAccount = {
      accountNumber: data.accountNumber,
      customerName: payload.customerName,
      companyName: payload.companyName,
      email: payload.email,
      phone: payload.phone,
      accountType: payload.accountType,
      industry: payload.industry,
      region: payload.region,
      country: payload.country,
      postalCode: payload.postalCode,
      state: payload.state,
      street1: payload.street1,
      street2: payload.street2,
      city: payload.city,
      address: payload.address,
      notes: payload.notes,
      createdAt: data.createdAt,
    };
    currentCustomerAccounts = [
      createdAccount,
      ...currentCustomerAccounts.filter(
        (a) => a.accountNumber !== createdAccount.accountNumber,
      ),
    ];
    populateCustomerAccountDetails(currentCustomerAccounts);
    showCustomerAccountView("details");
    setCustomerAccountAlert(
      customerAccountDetailsAlert,
      `Customer account created successfully. Account Number: ${data.accountNumber}`,
      false,
    );
  } catch (err) {
    console.error("Customer account creation failed:", err);
    setCustomerAccountAlert(
      customerAccountAlert,
      "Unable to reach the server. Please check your connection and try again.",
      true,
    );
  } finally {
    if (createCustomerAccountBtn) {
      createCustomerAccountBtn.disabled = false;
      createCustomerAccountBtn.textContent = "Create Account";
    }
  }
});

// =============================
// Fill the Wallet (Stripe)
// =============================

const walletFillModal = document.getElementById("walletFillModal");
const closeWalletFillModal = document.getElementById("closeWalletFillModal");
const cancelWalletFillBtn = document.getElementById("cancelWalletFillBtn");
const walletBackBtn = document.getElementById("walletBackBtn");
const walletContinueStripeBtn = document.getElementById(
  "walletContinueStripeBtn",
);
const walletPayNowBtn = document.getElementById("walletPayNowBtn");
const walletAccountSummary = document.getElementById("walletAccountSummary");
const walletFillAlert = document.getElementById("walletFillAlert");
const walletAmountStep = document.getElementById("walletAmountStep");
const walletStripeStep = document.getElementById("walletStripeStep");
const walletCustomAmount = document.getElementById("walletCustomAmount");
const walletStripeAmountBadge = document.getElementById(
  "walletStripeAmountBadge",
);
const walletStripePaymentElement = document.getElementById(
  "walletStripePaymentElement",
);

let activeWalletAccount = null;
let activeWalletAmountDollars = 25;
let walletStripeInstance = null;
let walletStripeElements = null;
let walletPaymentElement = null;

function setWalletAlert(message, isError) {
  setCustomerAccountAlert(walletFillAlert, message, isError);
}

function loadStripeJs() {
  if (window.Stripe) return Promise.resolve(window.Stripe);
  return new Promise((resolve, reject) => {
    const existing = document.querySelector(
      'script[src="https://js.stripe.com/v3/"]',
    );
    if (existing) {
      existing.addEventListener("load", () => resolve(window.Stripe));
      existing.addEventListener("error", () =>
        reject(new Error("Failed to load Stripe.js")),
      );
      return;
    }
    const script = document.createElement("script");
    script.src = "https://js.stripe.com/v3/";
    script.async = true;
    script.onload = () => resolve(window.Stripe);
    script.onerror = () => reject(new Error("Failed to load Stripe.js"));
    document.head.appendChild(script);
  });
}

function showWalletStep(step) {
  const isStripe = step === "stripe";
  walletAmountStep?.classList.toggle("hidden", isStripe);
  walletStripeStep?.classList.toggle("hidden", !isStripe);
  walletContinueStripeBtn?.classList.toggle("hidden", isStripe);
  walletBackBtn?.classList.toggle("hidden", !isStripe);
  walletPayNowBtn?.classList.toggle("hidden", !isStripe);
}

function openWalletFillModal(account) {
  activeWalletAccount = account;
  setWalletAlert("");
  if (walletAccountSummary) {
    walletAccountSummary.textContent = `Account ${account.accountNumber || ""} • ${account.customerName || account.email || ""}`;
  }
  if (walletCustomAmount) {
    walletCustomAmount.value = "25.00";
  }
  document.querySelectorAll(".wallet-preset-btn").forEach((btn) => {
    const isDefault = btn.getAttribute("data-wallet-preset") === "25";
    btn.className = isDefault
      ? "wallet-preset-btn py-2.5 text-xs font-bold border-2 border-[#082557] bg-white rounded-xl text-[#082557] cursor-pointer transition-colors"
      : "wallet-preset-btn py-2.5 text-xs font-bold border border-slate-200 bg-white rounded-xl hover:border-slate-300 text-slate-700 cursor-pointer transition-colors";
  });
  if (walletPaymentElement) {
    walletPaymentElement.unmount();
    walletPaymentElement = null;
  }
  if (walletStripePaymentElement) {
    walletStripePaymentElement.innerHTML = "";
  }
  showWalletStep("amount");
  walletFillModal?.classList.remove("hidden");
}

function hideWalletFillModal() {
  walletFillModal?.classList.add("hidden");
  if (walletPaymentElement) {
    walletPaymentElement.unmount();
    walletPaymentElement = null;
  }
}

document.querySelectorAll(".wallet-preset-btn").forEach((btn) => {
  btn.addEventListener("click", () => {
    const val = btn.getAttribute("data-wallet-preset");
    if (walletCustomAmount && val) {
      walletCustomAmount.value = Number(val).toFixed(2);
    }
    document.querySelectorAll(".wallet-preset-btn").forEach((other) => {
      const active = other === btn;
      other.className = active
        ? "wallet-preset-btn py-2.5 text-xs font-bold border-2 border-[#082557] bg-white rounded-xl text-[#082557] cursor-pointer transition-colors"
        : "wallet-preset-btn py-2.5 text-xs font-bold border border-slate-200 bg-white rounded-xl hover:border-slate-300 text-slate-700 cursor-pointer transition-colors";
    });
  });
});

closeWalletFillModal?.addEventListener("click", hideWalletFillModal);
cancelWalletFillBtn?.addEventListener("click", hideWalletFillModal);
walletFillModal?.addEventListener("click", (e) => {
  if (e.target === walletFillModal) {
    hideWalletFillModal();
  }
});

walletBackBtn?.addEventListener("click", () => {
  setWalletAlert("");
  if (walletPaymentElement) {
    walletPaymentElement.unmount();
    walletPaymentElement = null;
  }
  showWalletStep("amount");
});

walletContinueStripeBtn?.addEventListener("click", async () => {
  if (!activeWalletAccount) return;
  setWalletAlert("");

  const dollars = parseFloat(walletCustomAmount?.value || "0");
  if (Number.isNaN(dollars) || dollars < 1) {
    setWalletAlert("Please enter a valid amount of at least $1.00.", true);
    walletCustomAmount?.focus();
    return;
  }

  const amountCents = Math.round(dollars * 100);
  activeWalletAmountDollars = Number((amountCents / 100).toFixed(2));
  walletContinueStripeBtn.disabled = true;
  walletContinueStripeBtn.textContent = "Loading Stripe...";

  try {
    const StripeFn = await loadStripeJs();
    const response = await fetch("/api/payment/create-payment-intent", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        amount: amountCents,
        email: activeWalletAccount.email || "",
        name: activeWalletAccount.customerName || "Customer",
        accountNumber: activeWalletAccount.accountNumber || "",
      }),
    });

    const data = await response.json().catch(() => ({}));
    if (!response.ok || !data.clientSecret || !data.publishableKey) {
      setWalletAlert(
        data.error?.message ||
        data.error ||
        `Unable to initialize Stripe payment (HTTP ${response.status}).`,
        true,
      );
      return;
    }

    walletStripeInstance = StripeFn(data.publishableKey);
    walletStripeElements = walletStripeInstance.elements({
      clientSecret: data.clientSecret,
      appearance: {
        theme: "stripe",
        rules: {
          ".Label": {
            paddingLeft: "8px",
          },
        },
      },
    });

    if (walletStripePaymentElement) {
      walletStripePaymentElement.innerHTML = "";
    }
    walletPaymentElement = walletStripeElements.create("payment");
    walletPaymentElement.mount("#walletStripePaymentElement");

    if (walletStripeAmountBadge) {
      walletStripeAmountBadge.textContent =
        data.amountFormatted || `USD ${dollars.toFixed(2)}`;
    }
    if (walletPayNowBtn) {
      walletPayNowBtn.textContent = `Pay ${data.amountFormatted || `USD ${dollars.toFixed(2)}`}`;
      walletPayNowBtn.disabled = false;
    }

    showWalletStep("stripe");
  } catch (err) {
    console.error("Failed to initialize Stripe wallet top-up:", err);
    setWalletAlert(err.message || "Unable to load Stripe payment form.", true);
  } finally {
    walletContinueStripeBtn.disabled = false;
    walletContinueStripeBtn.textContent = "Continue to Stripe";
  }
});

walletPayNowBtn?.addEventListener("click", async () => {
  if (!walletStripeInstance || !walletStripeElements) return;
  setWalletAlert("");
  walletPayNowBtn.disabled = true;
  const originalLabel = walletPayNowBtn.textContent;
  walletPayNowBtn.textContent = "Processing...";

  try {
    const { error, paymentIntent } = await walletStripeInstance.confirmPayment({
      elements: walletStripeElements,
      redirect: "if_required",
    });

    if (error) {
      setWalletAlert(
        error.message || "Payment failed. Please check your card details.",
        true,
      );
      walletPayNowBtn.disabled = false;
      walletPayNowBtn.textContent = originalLabel;
      return;
    }

    if (paymentIntent && paymentIntent.status === "succeeded") {
      try {
        const topUpRes = await fetch("/api/customer-accounts/wallet/topup", {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({
            accountNumber: activeWalletAccount?.accountNumber || "",
            amount: activeWalletAmountDollars,
            currency: "USD",
            stripePaymentIntentId: paymentIntent.id,
            description: "Stripe wallet top-up",
          }),
        });
        const topUpData = await topUpRes.json().catch(() => ({}));
        if (
          topUpRes.ok &&
          topUpData.success &&
          typeof topUpData.balance === "number"
        ) {
          currentCustomerAccounts = currentCustomerAccounts.map((acc) =>
            acc.accountNumber === activeWalletAccount?.accountNumber
              ? { ...acc, walletBalance: topUpData.balance }
              : acc,
          );
          populateCustomerAccountDetails(currentCustomerAccounts);
          hideWalletFillModal();
          showCustomerAccountView("details");
          customerAccountModal?.classList.remove("hidden");
          setWalletAlert(
            `Wallet funded! New balance: $${Number(topUpData.balance).toFixed(2)} USD (Payment ID: ${paymentIntent.id})`,
            false,
          );
          return;
        } else {
          setWalletAlert(
            `Stripe payment succeeded (${paymentIntent.id}), but failed to update wallet record: ${topUpData.error || `HTTP ${topUpRes.status}`}`,
            true,
          );
        }
      } catch (saveErr) {
        console.error("Failed to save wallet top-up:", saveErr);
        setWalletAlert(
          `Stripe payment succeeded (${paymentIntent.id}), but could not record wallet balance.`,
          true,
        );
      }
      walletPayNowBtn.classList.add("hidden");
      walletBackBtn?.classList.add("hidden");
    } else {
      setWalletAlert(
        `Payment status: ${paymentIntent?.status || "submitted"}. Please check your Stripe dashboard.`,
        false,
      );
      walletPayNowBtn.disabled = false;
      walletPayNowBtn.textContent = originalLabel;
    }
  } catch (err) {
    console.error("Stripe confirmPayment error:", err);
    setWalletAlert("Unexpected error while confirming payment.", true);
    walletPayNowBtn.disabled = false;
    walletPayNowBtn.textContent = originalLabel;
  }
});

// =============================
// Wallet Transaction History
// =============================

const walletHistoryModal = document.getElementById("walletHistoryModal");
const closeWalletHistoryModal = document.getElementById(
  "closeWalletHistoryModal",
);
const closeWalletHistoryFooterBtn = document.getElementById(
  "closeWalletHistoryFooterBtn",
);
const walletHistorySubtitle = document.getElementById("walletHistorySubtitle");
const walletHistoryBalance = document.getElementById("walletHistoryBalance");
const walletHistoryAlert = document.getElementById("walletHistoryAlert");
const walletHistoryList = document.getElementById("walletHistoryList");

function hideWalletHistoryModal() {
  walletHistoryModal?.classList.add("hidden");
}

closeWalletHistoryModal?.addEventListener("click", hideWalletHistoryModal);
closeWalletHistoryFooterBtn?.addEventListener("click", hideWalletHistoryModal);
walletHistoryModal?.addEventListener("click", (e) => {
  if (e.target === walletHistoryModal) {
    hideWalletHistoryModal();
  }
});

async function openWalletHistoryModal(account) {
  if (!account?.accountNumber) return;
  setCustomerAccountAlert(walletHistoryAlert, "");
  if (walletHistorySubtitle) {
    walletHistorySubtitle.textContent = `Account ${account.accountNumber} • ${account.customerName || account.email || ""}`;
  }
  if (walletHistoryBalance) {
    walletHistoryBalance.textContent = `$${Number(account.walletBalance || 0).toFixed(2)} USD`;
  }
  if (walletHistoryList) {
    walletHistoryList.innerHTML = `<div class="text-xs text-slate-500 py-6 text-center">Loading transactions...</div>`;
  }
  walletHistoryModal?.classList.remove("hidden");

  try {
    const res = await fetch(
      `/api/customer-accounts/${encodeURIComponent(account.accountNumber)}/wallet/transactions`,
    );
    const data = await res.json().catch(() => ({}));
    if (!res.ok || !data.success) {
      if (walletHistoryList) walletHistoryList.innerHTML = "";
      setCustomerAccountAlert(
        walletHistoryAlert,
        data.error || `Failed to load transactions (HTTP ${res.status}).`,
        true,
      );
      return;
    }

    if (walletHistoryBalance) {
      walletHistoryBalance.textContent = `$${Number(data.balance || 0).toFixed(2)} ${data.currency || "USD"}`;
    }

    const txs = Array.isArray(data.transactions) ? data.transactions : [];
    if (txs.length === 0) {
      if (walletHistoryList) {
        walletHistoryList.innerHTML = `<div class="text-xs text-slate-500 py-6 text-center border border-dashed border-slate-200 rounded-xl">No transactions recorded yet for this account.</div>`;
      }
      return;
    }

    if (walletHistoryList) {
      walletHistoryList.innerHTML = txs
        .map((tx) => {
          const dt = tx.createdAt
            ? new Date(tx.createdAt).toLocaleString()
            : "—";
          const amountNum = Number(tx.amount || 0).toFixed(2);
          const balAfterNum = Number(tx.balanceAfter || 0).toFixed(2);
          const isDeposit =
            String(tx.transactionType || "").toLowerCase() === "deposit";
          return `
            <div class="border border-slate-200 rounded-xl p-3.5 flex items-center justify-between gap-3 bg-white">
              <div class="space-y-0.5 min-w-0">
                <div class="flex items-center gap-2">
                  <span class="text-xs font-semibold text-slate-900">${escapeCustomerAccountHtml(tx.transactionType || "Deposit")}</span>
                  <span class="px-1.5 py-0.5 text-[10px] font-medium rounded bg-emerald-100 text-emerald-800">${escapeCustomerAccountHtml(tx.status || "Succeeded")}</span>
                </div>
                <div class="text-[11px] text-slate-600 truncate">${escapeCustomerAccountHtml(tx.description || "Wallet top-up")}</div>
                <div class="text-[10px] text-slate-400 font-mono truncate">${escapeCustomerAccountHtml(tx.stripePaymentIntentId || "")} • ${escapeCustomerAccountHtml(dt)}</div>
              </div>
              <div class="text-right shrink-0">
                <div class="text-sm font-bold ${isDeposit ? "text-emerald-700" : "text-slate-900"}">
                  ${isDeposit ? "+" : "-"}$${amountNum} ${escapeCustomerAccountHtml(tx.currency || "USD")}
                </div>
                <div class="text-[11px] text-slate-500">Bal: $${balAfterNum}</div>
              </div>
            </div>
          `;
        })
        .join("");
    }
  } catch (err) {
    console.error("Failed to load wallet history:", err);
    if (walletHistoryList) walletHistoryList.innerHTML = "";
    setCustomerAccountAlert(
      walletHistoryAlert,
      "Unable to reach the server.",
      true,
    );
  }
}

// =============================
// Logout & Close Tab / End Application
// =============================

const logoutBtn = document.getElementById("logoutBtn");
const menuLogoutBtn = document.getElementById("menuLogoutBtn");
const logoutConfirmModal = document.getElementById("logoutConfirmModal");
const cancelLogoutBtn = document.getElementById("cancelLogoutBtn");
const confirmLogoutBtn = document.getElementById("confirmLogoutBtn");

function showLogoutConfirmation() {
  desktopMenu?.classList.add("hidden");
  if (logoutConfirmModal) {
    logoutConfirmModal.classList.remove("hidden");
  } else if (
    confirm("Are you sure you want to log out and exit the application?")
  ) {
    executeLogout();
  }
}

function hideLogoutConfirmation() {
  logoutConfirmModal?.classList.add("hidden");
}

logoutBtn?.addEventListener("click", () => {
  showLogoutConfirmation();
});

menuLogoutBtn?.addEventListener("click", () => {
  showLogoutConfirmation();
});

cancelLogoutBtn?.addEventListener("click", () => {
  hideLogoutConfirmation();
});

logoutConfirmModal?.addEventListener("click", (e) => {
  if (e.target === logoutConfirmModal) {
    hideLogoutConfirmation();
  }
});

function executeLogout() {
  try {
    sessionStorage.clear();
  } catch (e) { }

  const currentTitle = document.title || "Anzee Private AI V205";
  const closeToken = "AnzeeAppClosing_" + Date.now();
  try {
    document.title = closeToken;
  } catch (_) { }

  // 1. Tell backend server to close window, shut down AI engines and terminate application
  const shutdownUrl = `/api/app/shutdown?token=${encodeURIComponent(closeToken)}&title=${encodeURIComponent(currentTitle)}`;
  try {
    if (navigator.sendBeacon) {
      navigator.sendBeacon(shutdownUrl);
    } else {
      fetch(shutdownUrl, { method: "POST", keepalive: true }).catch(() => { });
    }
  } catch (err) {
    fetch(shutdownUrl, { method: "POST", keepalive: true }).catch(() => { });
  }

  // 2. Disconnect beacon
  try {
    if (typeof sendDisconnectBeacon === "function") {
      sendDisconnectBeacon();
    }
  } catch (err) {
    console.error("Disconnect beacon failed:", err);
  }

  // 3. Attempt direct window close
  try {
    window.close();
  } catch (_) { }
  try {
    window.open("", "_self", "");
    window.close();
  } catch (_) { }

  // 4. Render clean closing overlay (never navigate to about:blank)
  try {
    document.body.innerHTML = `
      <div style="display:flex;height:100vh;align-items:center;justify-content:center;background-color:#0b1120;color:#ffffff;font-family:system-ui,-apple-system,sans-serif;">
        <div style="text-align:center;padding:2rem;">
          <div style="width:38px;height:38px;border:3px solid rgba(255,255,255,0.2);border-top-color:#38bdf8;border-radius:50%;animation:spin 0.8s linear infinite;margin:0 auto 1.25rem;"></div>
          <style>@keyframes spin{to{transform:rotate(360deg)}}</style>
          <h2 style="font-size:1.15rem;font-weight:600;margin-bottom:0.35rem;color:#f8fafc;">Closing Application…</h2>
          <p style="font-size:0.825rem;color:#94a3b8;margin:0;">Stopping AI engines and exiting.</p>
        </div>
      </div>
    `;
  } catch (_) { }
}

confirmLogoutBtn?.addEventListener("click", () => {
  hideLogoutConfirmation();
  executeLogout();
});
