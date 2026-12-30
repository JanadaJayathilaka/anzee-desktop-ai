/* ============================================================
   Data Bank / File Repository UI Module
   Backed by SQLite via REST API
   ============================================================ */

"use strict";

// ──────────────────────────────────────────────────────────────
// State
// ──────────────────────────────────────────────────────────────
let fileRepoData = [];          // flat list from server (DataBankItem[])
let expandedState = {};         // { [id]: boolean }  – persists across re-renders
let expandedFileState = {};     // { [id]: boolean }  – file chat preview expand state
let fileMessagesCache = {};     // { [id]: Array<{ index, role, senderLabel, timestamp, content }> }
let fileCheckedMessages = {};   // { [id]: Set<number> }

let fileRepoCurrentParent = null;
let fileRepoEditMode = false;
let fileRepoEditItemId = null;
let fileRepoSelectedFile = null;   // the actual File object from <input type="file">
let fileRepoListenersInitialized = false;
let inFlightRestores = new Set();

// ──────────────────────────────────────────────────────────────
// Helpers
// ──────────────────────────────────────────────────────────────
function escapeHtml(str) {
    if (!str) return '';
    return String(str)
        .replace(/&/g, '&amp;')
        .replace(/</g, '&lt;')
        .replace(/>/g, '&gt;')
        .replace(/"/g, '&quot;')
        .replace(/'/g, '&#039;');
}

function fileRepoFormatAttachedOn(dateStr) {
    if (!dateStr) return '';
    const match = String(dateStr).trim().match(/^(\d{4})-(\d{2})-(\d{2})/);
    const months = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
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

function fileRepoCleanDescription(myRef) {
    if (!myRef) return '';
    return String(myRef).replace(/\(?Exported session \d+\)?/gi, '').trim();
}

function formatFileSize(bytes) {
    if (bytes === undefined || bytes === null || bytes === '') return '0 B';
    const b = parseInt(bytes, 10);
    if (isNaN(b) || b === 0) return '0 B';
    const k = 1024;
    const sizes = ['B', 'KB', 'MB', 'GB', 'TB'];
    const i = Math.floor(Math.log(b) / Math.log(k));
    return parseFloat((b / Math.pow(k, i)).toFixed(2)) + ' ' + sizes[i];
}

function showDataBankNotification(message, isError = false) {
    const toast = document.createElement("div");
    toast.className = `fileRepo-toast ${isError ? 'fileRepo-toast-error' : 'fileRepo-toast-success'}`;

    const iconName = isError ? 'close' : 'check';
    const iconBg = isError ? '#e5484d' : '#10b981';
    const barBg = isError ? '#e5484d' : '#10b981';

    toast.innerHTML = `
        <div style="display:flex;align-items:center;gap:12px;">
            <div style="width:30px;height:30px;border-radius:50%;background-color:${iconBg};display:flex;align-items:center;justify-content:center;flex-shrink:0;">
                <i class="material-icons" style="font-size:18px;color:#ffffff;">${iconName}</i>
            </div>
            <div style="display:flex;flex-direction:column;gap:6px;flex:1;">
                <span style="color:#1e293b;font-size:14px;font-weight:500;line-height:1.4;">${message}</span>
                <div style="width:100%;height:3px;background-color:#e2e8f0;border-radius:2px;overflow:hidden;">
                    <div class="fileRepo-toast-bar" style="width:100%;height:100%;background-color:${barBg};transition:width 3s linear;"></div>
                </div>
            </div>
        </div>
    `;

    document.body.appendChild(toast);

    setTimeout(() => {
        toast.classList.add("fileRepo-toast-show");
        const bar = toast.querySelector(".fileRepo-toast-bar");
        if (bar) bar.style.width = "0%";
    }, 20);

    setTimeout(() => {
        toast.classList.remove("fileRepo-toast-show");
        setTimeout(() => toast.remove(), 300);
    }, 3000);
}

function getLevelColor(level) {
    const colors = { 0: '#475569', 1: '#b517e0', 2: '#05bc57', 3: '#0653d5', 4: '#2196f3' };
    return colors[Math.min(level || 0, 4)] || '#475569';
}

function fileRepoGetBoxIcon(type, displayLevel) {
    const isFolder = type === 'Folder';
    const colors = {
        0: { bg: '#e2e8f0', icon: '#475569' },
        1: { bg: '#f3e8ff', icon: '#b517e0' },
        2: { bg: '#dcfce7', icon: '#05bc57' },
        3: { bg: '#dbeafe', icon: '#0653d5' },
        4: { bg: '#e0f2fe', icon: '#2196f3' }
    };
    const c = colors[Math.min(displayLevel || 0, 4)] || colors[0];
    const iconName = isFolder ? 'folder_open' : 'description';

    return `<div style="width:28px;height:28px;border-radius:6px;background-color:${c.bg};display:inline-flex;align-items:center;justify-content:center;flex-shrink:0;margin-right:8px;">
        <i class="material-icons" style="font-size:17px;color:${c.icon};">${iconName}</i>
    </div>`;
}

// ──────────────────────────────────────────────────────────────
// Build tree from flat list & calculate folder sizes recursively
// ──────────────────────────────────────────────────────────────
function buildTree(items) {
    const map = {};
    items.forEach(item => {
        if (expandedState[item.id] === undefined) {
            expandedState[item.id] = true;
        }
        map[item.id] = {
            ...item,
            id: item.id,
            name: item.name,
            type: item.type,
            parentId: item.parentId,
            path: item.path || '',
            fileExtension: item.fileExtension || '',
            fileSize: item.fileSize || '',
            myRef: item.myRef || '',
            attachedBy: item.attachedBy || '',
            isSession: (item.isSession === true || item.isSession === 1 || item.isSession === 'true' || item.isSession === '1' || (item.type !== 'Folder' && (item.fileExtension === '.html' || /Exported session/i.test(item.myRef || '')))),
            isRestored: (item.isRestored === true || item.isRestored === 1 || item.isRestored === 'true' || item.isRestored === '1'),
            attachedOn: item.attachedOn || '',
            children: [],
            expanded: expandedState[item.id],
            level: 0,
            parentLevel: 0,
            calculatedSize: 0
        };
    });

    const roots = [];
    Object.values(map).forEach(node => {
        if (!node.parentId || !map[node.parentId]) {
            roots.push(node);
        } else {
            map[node.parentId].children.push(node);
        }
    });

    function assignTreeInfo(node, lvl, parentLvl) {
        node.level = lvl;
        node.parentLevel = parentLvl;
        node.children.forEach(c => assignTreeInfo(c, lvl + 1, lvl));
    }
    roots.forEach(r => assignTreeInfo(r, 0, 0));

    // Recursively sum file sizes for folders
    function calculateSize(node) {
        if (node.type !== 'Folder') {
            const sz = parseInt(node.fileSize, 10);
            node.calculatedSize = isNaN(sz) ? 0 : sz;
            return node.calculatedSize;
        }
        let total = 0;
        node.children.forEach(child => {
            total += calculateSize(child);
        });
        node.calculatedSize = total;
        return total;
    }
    roots.forEach(r => calculateSize(r));

    // Sort children descending by ID (newest first)
    function sortChildren(node) {
        if (node.children && node.children.length > 0) {
            node.children.sort((a, b) => (b.id || 0) - (a.id || 0));
            node.children.forEach(sortChildren);
        }
    }
    roots.forEach(r => sortChildren(r));

    return roots;
}

// ──────────────────────────────────────────────────────────────
// Load from server
// ──────────────────────────────────────────────────────────────
async function fileRepoLoadFromServer() {
    try {
        const res = await fetch('/api/databank/items');
        if (!res.ok) throw new Error('Failed to load session vault items');
        fileRepoData = await res.json();
    } catch (e) {
        console.error(e);
        showDataBankNotification('Could not load Session Vault data.', true);
        fileRepoData = [];
    }
}

// ──────────────────────────────────────────────────────────────
// Render
// ──────────────────────────────────────────────────────────────
function fileRepoOnSearch(val) {
    fileRepoRenderTable(val);
}
window.fileRepoOnSearch = fileRepoOnSearch;

function fileRepoRenderTable(searchTerm) {
    const tbody = document.getElementById('fileRepoTableBody');
    if (!tbody) return;
    tbody.innerHTML = '';

    const tree = buildTree(fileRepoData);
    const searchInput = document.getElementById('tFileRepositoryGridSearch');
    const rawSearch = (searchTerm !== undefined ? searchTerm : (searchInput ? searchInput.value : '')).toLowerCase().trim();
    const terms = rawSearch.split('++').map(t => t.trim()).filter(Boolean);

    const matchingNodeIds = new Set();
    const visibleNodeIds = new Set();

    if (terms.length > 0) {
        function checkMatch(node) {
            const name = (node.name || '').toLowerCase();
            const desc = (fileRepoCleanDescription(node.myRef) || '').toLowerCase();
            const creator = (node.attachedBy || '').toLowerCase();
            const ext = (node.fileExtension || '').toLowerCase();
            const fullText = `${name} ${desc} ${creator} ${ext}`;

            const isMatch = terms.some(term => fullText.includes(term));
            if (isMatch) {
                matchingNodeIds.add(node.id);
                function addAllDescendants(n) {
                    visibleNodeIds.add(n.id);
                    if (n.children && n.children.length > 0) {
                        n.children.forEach(addAllDescendants);
                    }
                }
                addAllDescendants(node);
            }

            let childMatched = false;
            if (node.children && node.children.length > 0) {
                node.children.forEach(child => {
                    if (checkMatch(child)) childMatched = true;
                });
            }

            if (isMatch || childMatched) {
                visibleNodeIds.add(node.id);
                return true;
            }
            return false;
        }

        tree.forEach(root => {
            visibleNodeIds.add(root.id);
            if (root.children) {
                root.children.forEach(child => checkMatch(child));
            }
        });
    }

    function renderNode(node, visible) {
        if (terms.length > 0 && !visibleNodeIds.has(node.id)) {
            return;
        }

        const isFolder = node.type === 'Folder';
        const isHtmlFile = !isFolder && (node.isSession === true || node.isSession === 1 || node.isSession === 'true' || node.isSession === '1' || node.fileExtension === '.html' || /Exported session/i.test(node.myRef || ''));
        const indentClass = `fileRepo-indent${Math.min(node.level, 4)}`;

        // Folders use their own level color; Files inherit their parent folder's level color
        const colorLevel = isFolder ? node.level : node.parentLevel;
        const itemColor = getLevelColor(colorLevel);
        const isRoot = (node.parentId === 0);
        const isExpanded = terms.length > 0 ? true : (expandedState[node.id] !== false);
        const isFileExpanded = isHtmlFile && expandedFileState[node.id] === true;
        const isRestoring = inFlightRestores.has(node.id);
        const canRestore = !isFolder &&
            (node.isSession === true || node.isSession === 1 || node.isSession === 'true' || node.isSession === '1' || node.fileExtension === '.html' || /Exported session/i.test(node.myRef || '')) &&
            !isRestoring;
        const cleanDesc = fileRepoCleanDescription(node.myRef).trim();

        const row = document.createElement('tr');
        row.id = `fileRepoRow-${node.id}`;
        row.className = node.level > 0 ? 'fileRepo-nestedRow' : '';
        if (visible) row.classList.add('fileRepo-visible');

        // Chevron icon for folders and HTML session files
        const chevron = isFolder
            ? `<span class="fileRepo-expandIcon" onclick="fileRepoToggleExpand(${node.id})" style="cursor:pointer;">
                   <i class="material-icons" style="font-size:18px;color:${getLevelColor(node.level)};">
                       ${isExpanded ? 'keyboard_arrow_down' : 'chevron_right'}
                   </i>
               </span>`
            : isHtmlFile
                ? `<span class="fileRepo-expandIcon" onclick="fileRepoToggleFileExpand(${node.id})" style="cursor:pointer;" title="Show conversation">
                       <i class="material-icons" style="font-size:18px;color:${itemColor};">
                           ${isFileExpanded ? 'keyboard_arrow_down' : 'chevron_right'}
                       </i>
                   </span>`
                : `<span style="width:18px;display:inline-block;"></span>`;

        row.innerHTML = `
            <td>
                <div class="fileRepo-titleCell ${indentClass}">
                    ${chevron}
                    ${fileRepoGetBoxIcon(node.type, colorLevel)}
                    <span style="font-weight:500;color:#1e293b;" title="${escapeHtml(node.name || '')}">${escapeHtml((node.name || '').length > 50 ? (node.name || '').slice(0, 50) + '...' : (node.name || ''))}</span>
                </div>
            </td>
            <td><span style="font-weight:600;color:${itemColor};">${escapeHtml(node.type || '')}</span></td>
            <td><span style="font-weight:600;color:${itemColor};">${formatFileSize(node.calculatedSize)}</span></td>
            <td><span style="color:#475569; display:block; overflow:hidden; text-overflow:ellipsis; white-space:nowrap;" title="${escapeHtml(node.attachedBy || '')}">${escapeHtml(node.attachedBy || '')}</span></td>
            <td><span style="color:#475569;">${escapeHtml(fileRepoFormatAttachedOn(node.attachedOn))}</span></td>
            <td>
                <div class="fileRepo-actions">
                    ${isRoot
                ? `<button class="fileRepo-actionBtn" onclick="fileRepoOpenAddModal(${node.id})" title="Add folder">
                               <i class="material-icons" style="color:${getLevelColor(node.level)};font-size:19px;">add_circle</i>
                           </button>`
                : `<div style="width:24px;height:24px;flex-shrink:0;display:inline-block;"></div>`}
                    <button class="fileRepo-actionBtn"
                        id="fileRepoRestoreBtn-${node.id}"
                        title="${isRestoring ? 'Moving to main chat sessions...' : 'Restore to sessions'}"
                        style="${!canRestore ? 'opacity:0.3;pointer-events:none;' : ''}"
                        ${!canRestore ? 'disabled' : ''}
                        onclick="fileRepoRestoreItemPrompt(${node.id})">
                        <img src="/images/RestoreToSession.png" alt="Restore" style="width:18px;height:18px;min-width:18px;min-height:18px;max-width:18px;max-height:18px;object-fit:contain;vertical-align:middle;display:inline-block;" />
                    </button>
                    <button class="fileRepo-actionBtn" title="Download"
                        style="${isFolder ? 'opacity:0.3;pointer-events:none;' : ''}"
                        onclick="downloadDataBankFile(${node.id})">
                        <i class="material-icons" style="color:#1e293b;font-size:18px;">file_download</i>
                    </button>
                    <button class="fileRepo-actionBtn" title="PDF"
                        style="${isFolder ? 'opacity:0.3;pointer-events:none;' : ''}"
                        ${isFolder ? 'disabled' : ''}
                        onclick="downloadDataBankPdf(${node.id})">
                        <img src="/images/pdf.png" alt="PDF" style="width:18px;height:18px;min-width:18px;min-height:18px;max-width:18px;max-height:18px;object-fit:contain;vertical-align:middle;display:inline-block;" />
                    </button>
                    <button class="fileRepo-actionBtn" title="Edit"
                        style="${isRoot ? 'opacity:0.3;pointer-events:none;' : ''}"
                        onclick="fileRepoOpenEditModal(${node.id})">
                        <i class="material-icons" style="color:#1e293b;font-size:18px;">edit</i>
                    </button>
                    <button class="fileRepo-actionBtn" title="Delete"
                        style="${isRoot ? 'opacity:0.3;pointer-events:none;' : ''}"
                        onclick="fileRepoDeleteItem(${node.id})">
                        <span class="material-symbols-outlined" style="color:#f43f5e;font-size:18px;vertical-align:middle;display:inline-block;">delete</span>
                    </button>
                </div>
            </td>`;

        tbody.appendChild(row);

        // If this HTML session file is expanded, render the full chat inside the Title column
        if (isHtmlFile && isFileExpanded) {
            const chatRow = document.createElement('tr');
            chatRow.id = `fileRepoChatRow-${node.id}`;
            chatRow.className = 'fileRepo-visible fileRepo-chatRow';
            chatRow.innerHTML = `
                <td class="fileRepo-chatCell">
                    ${fileRepoRenderChatPreview(node.id)}
                </td>
                <td></td>
                <td></td>
                <td></td>
                <td></td>
                <td></td>
            `;
            tbody.appendChild(chatRow);
        }

        // Recurse into children only if folder is expanded
        if (isFolder && isExpanded && node.children.length > 0) {
            node.children.forEach(child => renderNode(child, visible));
        }
    }

    tree.forEach(root => renderNode(root, true));

    // Filler row to ensure vertical borders stretch full height to the bottom
    const fillerRow = document.createElement('tr');
    fillerRow.className = 'fileRepo-fillerRow';
    fillerRow.innerHTML = `
        <td></td>
        <td></td>
        <td></td>
        <td></td>
        <td></td>
        <td></td>
    `;
    tbody.appendChild(fillerRow);
}

// ──────────────────────────────────────────────────────────────
// Expand / Collapse – toggle expandedState then re-render
// ──────────────────────────────────────────────────────────────
function fileRepoToggleExpand(id) {
    const item = fileRepoData.find(f => f.id === id);
    if (!item || item.type !== 'Folder') return;
    expandedState[id] = expandedState[id] === false ? true : false;
    fileRepoRenderTable();
}

function fileRepoResetToInitialState() {
    fileCheckedMessages = {};
    expandedFileState = {};
    expandedState = {};
    fileRepoData.forEach(item => {
        if (item.type === 'Folder') {
            expandedState[item.id] = item.parentId === 0;
        }
    });

    const searchInput = document.getElementById('tFileRepositoryGridSearch');
    if (searchInput) {
        searchInput.value = '';
    }

    fileRepoRenderTable();
}

async function fileRepoToggleFileExpand(id) {
    const isNowExpanded = !expandedFileState[id];
    expandedFileState[id] = isNowExpanded;

    if (isNowExpanded && !fileMessagesCache[id]) {
        fileRepoRenderTable();
        try {
            const userName = document.getElementById('userName')?.textContent?.trim() || '';
            const query = userName ? `?userName=${encodeURIComponent(userName)}` : '';
            const res = await fetch(`/api/databank/items/${id}/messages${query}`);
            if (!res.ok) throw new Error('Failed to load conversation messages');
            const data = await res.json();
            fileMessagesCache[id] = Array.isArray(data.messages) ? data.messages : [];
        } catch (err) {
            console.error('Error loading vault chat messages:', err);
            fileMessagesCache[id] = [];
        }
    }

    fileRepoRenderTable();
}

function fileRepoGetActiveCheckedNodeId() {
    for (const [idStr, set] of Object.entries(fileCheckedMessages)) {
        if (set && set.size > 0) {
            return Number(idStr);
        }
    }
    return null;
}

function fileRepoRenderChatPreview(nodeId) {
    const msgs = fileMessagesCache[nodeId];
    if (!msgs) {
        return `<div class="fileRepo-chatEmpty">Loading conversation...</div>`;
    }
    if (msgs.length === 0) {
        return `<div class="fileRepo-chatEmpty">No messages found in this file.</div>`;
    }

    const activeCheckedNodeId = fileRepoGetActiveCheckedNodeId();
    const isLockedByOther = activeCheckedNodeId !== null && activeCheckedNodeId !== nodeId;
    const checkedSet = fileCheckedMessages[nodeId] || new Set();
    const hasAnyChecked = checkedSet.size > 0;
    let qNum = 0;

    const itemsHtml = msgs.map((msg) => {
        const isUser = msg.role === 'user';
        if (isUser) {
            qNum += 1;
        }
        const qaLabel = isUser ? `Q${qNum}` : `A${qNum || 1}`;
        const isChecked = checkedSet.has(msg.index);
        const isCheckDisabled = isLockedByOther;
        const isActionDisabled = isLockedByOther || (hasAnyChecked && !isChecked);
        const bubbleClass = isUser ? 'fileRepo-chatBubble-user' : 'fileRepo-chatBubble-ai';
        const senderColor = isUser ? '#2563eb' : '#9333ea';
        const badgeBg = isUser ? '#dbeafe' : '#f3e8ff';
        const checkDisabledStyle = isCheckDisabled ? 'opacity:0.8;pointer-events:none;' : '';
        const checkDisabledAttr = isCheckDisabled ? 'disabled' : '';
        const disabledStyle = isActionDisabled ? 'opacity:0.3;pointer-events:none;' : '';
        const disabledAttr = isActionDisabled ? 'disabled' : '';

        return `
            <div class="fileRepo-chatMsgRow">
                <div class="fileRepo-msgControls">
                    <input type="checkbox"
                        class="fileRepo-msgCheck"
                        title="Select message"
                        style="${checkDisabledStyle}"
                        ${checkDisabledAttr}
                        ${isChecked ? 'checked' : ''}
                        onchange="fileRepoToggleMsgCheck(${nodeId}, ${msg.index}, this.checked)" />
                    <button type="button"
                        class="fileRepo-msgActionBtn"
                        title="Download checked messages as PDF"
                        style="${disabledStyle}"
                        ${disabledAttr}
                        onclick="fileRepoDownloadCheckedPdf(${nodeId}, ${msg.index})">
                        <img src="/images/pdf.png" alt="PDF" style="width:15px;height:15px;object-fit:contain;" />
                    </button>
                    <button type="button"
                        class="fileRepo-msgActionBtn"
                        title="Copy checked messages"
                        style="${disabledStyle}"
                        ${disabledAttr}
                        onclick="fileRepoCopyCheckedMessages(${nodeId}, ${msg.index})">
                        <img src="/images/copy.png" alt="Copy" style="width:15px;height:15px;object-fit:contain;" />
                    </button>
                </div>
                <div class="fileRepo-chatBubble ${bubbleClass}">
                    <div class="fileRepo-chatBubbleHeader">
                        <span style="display:inline-flex;align-items:center;gap:6px;">
                            <span style="font-weight:700;font-size:10px;padding:1px 6px;border-radius:4px;background:${badgeBg};color:${senderColor};">${qaLabel}</span>
                            <span style="font-weight:600;color:${senderColor};font-size:11px;">${escapeHtml(msg.senderLabel || (isUser ? 'USER' : 'AI Assistant'))}</span>
                        </span>
                        <span style="color:#64748b;font-size:11px;">${escapeHtml(msg.timestamp || '')}</span>
                    </div>
                    <div class="fileRepo-chatBubbleBody">${escapeHtml(msg.content || '')}</div>
                </div>
            </div>
        `;
    }).join('');

    return `<div class="fileRepo-chatContainer">${itemsHtml}</div>`;
}

function fileRepoToggleMsgCheck(nodeId, msgIndex, isChecked) {
    if (!fileCheckedMessages[nodeId]) {
        fileCheckedMessages[nodeId] = new Set();
    }
    if (isChecked) {
        fileCheckedMessages[nodeId].add(msgIndex);
    } else {
        fileCheckedMessages[nodeId].delete(msgIndex);
    }

    document.querySelectorAll('tr.fileRepo-chatRow').forEach((chatRow) => {
        const rowNodeId = Number(chatRow.id.replace('fileRepoChatRow-', ''));
        const chatCell = chatRow.querySelector('.fileRepo-chatCell');
        if (!chatCell || Number.isNaN(rowNodeId)) return;
        const container = chatCell.querySelector('.fileRepo-chatContainer');
        const prevScrollTop = container ? container.scrollTop : 0;
        chatCell.innerHTML = fileRepoRenderChatPreview(rowNodeId);
        const newContainer = chatCell.querySelector('.fileRepo-chatContainer');
        if (newContainer) newContainer.scrollTop = prevScrollTop;
    });
}

function fileRepoGetSelectedIndices(nodeId, fallbackIndex) {
    const set = fileCheckedMessages[nodeId];
    if (set && set.size > 0) {
        return Array.from(set).sort((a, b) => a - b);
    }
    return [fallbackIndex];
}

async function fileRepoDownloadCheckedPdf(nodeId, fallbackIndex) {
    const indices = fileRepoGetSelectedIndices(nodeId, fallbackIndex);
    const userName = document.getElementById('userName')?.textContent?.trim() || '';
    const item = fileRepoData.find(f => f.id === nodeId);
    const fileName = `${(item && item.name) ? item.name : 'chat'}.pdf`;

    try {
        const res = await fetch(`/api/databank/items/${nodeId}/pdf`, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ indices, userName })
        });
        if (!res.ok) {
            throw new Error('Failed to generate PDF');
        }
        const blob = await res.blob();
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = fileName;
        document.body.appendChild(a);
        a.click();
        a.remove();
        URL.revokeObjectURL(url);
    } catch (err) {
        console.error('Error downloading selected messages PDF:', err);
        if (typeof showSessionNotification === 'function') {
            showSessionNotification('Failed to generate PDF for selected messages.', true);
        }
    }
}

async function fileRepoCopyCheckedMessages(nodeId, fallbackIndex) {
    const msgs = fileMessagesCache[nodeId] || [];
    const indices = new Set(fileRepoGetSelectedIndices(nodeId, fallbackIndex));

    let qNum = 0;
    const labeledMsgs = msgs.map((m) => {
        const isUser = m.role === 'user';
        if (isUser) qNum += 1;
        return {
            ...m,
            qaLabel: m.qaLabel || (isUser ? `Q${qNum}` : `A${qNum || 1}`)
        };
    });

    const selected = labeledMsgs.filter(m => indices.has(m.index));
    if (selected.length === 0) return;

    const text = selected
        .map(m => `[${m.qaLabel}] ${m.senderLabel}${m.timestamp ? ' (' + m.timestamp + ')' : ''}\n${m.content}`)
        .join('\n\n');

    try {
        if (navigator.clipboard && navigator.clipboard.writeText) {
            await navigator.clipboard.writeText(text);
        } else {
            const ta = document.createElement('textarea');
            ta.value = text;
            ta.style.position = 'fixed';
            ta.style.opacity = '0';
            document.body.appendChild(ta);
            ta.select();
            document.execCommand('copy');
            ta.remove();
        }
        if (typeof showSessionNotification === 'function') {
            showSessionNotification(`Copied ${selected.length} message${selected.length > 1 ? 's' : ''} to clipboard.`);
        }
    } catch (err) {
        console.error('Copy failed:', err);
    }
}

// ──────────────────────────────────────────────────────────────
// Helper – get level of a node by its id
// ──────────────────────────────────────────────────────────────
function getNodeLevel(id) {
    if (!id) return 0;
    const tree = buildTree(fileRepoData);
    let level = -1;
    function search(node, lvl) {
        if (node.id === id) { level = lvl; return; }
        node.children.forEach(c => search(c, lvl + 1));
    }
    tree.forEach(r => search(r, 0));
    return level;
}

// ──────────────────────────────────────────────────────────────
// Add Modal
// ──────────────────────────────────────────────────────────────
function fileRepoOpenAddModal(parentId = null) {
    fileRepoEditMode = false;
    fileRepoEditItemId = null;
    const rootItem = fileRepoData.find(f => f.parentId === 0);
    fileRepoCurrentParent = rootItem ? rootItem.id : (parentId || 0);
    fileRepoSelectedFile = null;

    const modal = document.getElementById('fileRepoAddModal');
    if (!modal) return;
    modal.classList.remove('hidden');

    const nameInput = document.getElementById('fileRepoItemName');
    if (nameInput) nameInput.value = '';

    const refInput = document.getElementById('fileRepoMyRef');
    if (refInput) refInput.value = '';

    const modalTitle = document.getElementById('fileRepoModalTitle');
    if (modalTitle) modalTitle.textContent = 'Add Folder';

    const modalSubtitle = document.getElementById('fileRepoModalSubtitle');
    if (modalSubtitle) {
        modalSubtitle.textContent = 'Create a folder in the Conversation vault';
        modalSubtitle.style.display = 'block';
    }

    const submitBtn = document.getElementById('fileRepoSubmitBtn');
    if (submitBtn) {
        submitBtn.textContent = 'Create';
        submitBtn.disabled = false;
        submitBtn.style.opacity = '1';
        submitBtn.style.cursor = 'pointer';
    }
}

// ──────────────────────────────────────────────────────────────
// Edit Modal
// ──────────────────────────────────────────────────────────────
function fileRepoOpenEditModal(itemId) {
    const item = fileRepoData.find(f => f.id === itemId);
    if (!item) { showDataBankNotification("Item not found.", true); return; }

    fileRepoEditMode = true;
    fileRepoEditItemId = itemId;

    const modal = document.getElementById('fileRepoAddModal');
    if (!modal) return;
    modal.classList.remove('hidden');

    const nameInput = document.getElementById('fileRepoItemName');
    if (nameInput) nameInput.value = item.name || '';

    const refInput = document.getElementById('fileRepoMyRef');
    if (refInput) refInput.value = fileRepoCleanDescription(item.myRef);

    const itemTypeSelect = document.getElementById('fileRepoItemType');
    if (itemTypeSelect) {
        itemTypeSelect.value = item.type === 'Folder' ? 'folder' : 'file';
        itemTypeSelect.disabled = true;
    }

    const fileTypeGroup = document.getElementById('fileRepoFileTypeGroup');
    if (fileTypeGroup) fileTypeGroup.style.display = 'none';

    const fileSelectionGroup = document.getElementById('fileRepoFileSelectionGroup');
    if (fileSelectionGroup) fileSelectionGroup.style.display = 'none';

    const modalTitle = document.getElementById('fileRepoModalTitle');
    if (modalTitle) modalTitle.textContent = item.type === 'Folder' ? 'Edit Folder' : 'Edit Item';

    const modalSubtitle = document.getElementById('fileRepoModalSubtitle');
    if (modalSubtitle) {
        modalSubtitle.textContent = '';
        modalSubtitle.style.display = 'none';
    }

    const submitBtn = document.getElementById('fileRepoSubmitBtn');
    if (submitBtn) {
        submitBtn.textContent = 'Update';
        submitBtn.disabled = false;
        submitBtn.style.opacity = '1';
        submitBtn.style.cursor = 'pointer';
    }
}

// ──────────────────────────────────────────────────────────────
// Close Modal
// ──────────────────────────────────────────────────────────────
function fileRepoCloseModal() {
    const modal = document.getElementById('fileRepoAddModal');
    if (modal) modal.classList.add('hidden');
    const submitBtn = document.getElementById('fileRepoSubmitBtn');
    if (submitBtn) {
        submitBtn.disabled = false;
        submitBtn.style.opacity = '1';
        submitBtn.style.cursor = 'pointer';
    }
    fileRepoCurrentParent = null;
    fileRepoEditMode = false;
    fileRepoEditItemId = null;
    fileRepoSelectedFile = null;
}

// ──────────────────────────────────────────────────────────────
// Delete (confirm modal)
// ──────────────────────────────────────────────────────────────
function fileRepoDeleteItem(id) {
    const modal = document.getElementById('mdConfDelFileRepo');
    if (modal) {
        modal.dataset.deleteId = id;
        modal.classList.remove('hidden');
    }
}

async function fileRepoDeleteItemConf() {
    const modal = document.getElementById('mdConfDelFileRepo');
    if (!modal) return;
    const id = parseInt(modal.dataset.deleteId);
    modal.classList.add('hidden');

    try {
        const res = await fetch(`/api/databank/items/${id}`, { method: 'DELETE' });
        if (!res.ok) {
            const err = await res.json().catch(() => ({}));
            showDataBankNotification(err.error || 'Delete failed.', true);
            return;
        }
        delete expandedState[id];
        await fileRepoLoadFromServer();
        fileRepoRenderTable();
        showDataBankNotification('Item deleted successfully.');
    } catch (e) {
        showDataBankNotification('Network error during delete.', true);
    }
}

// ──────────────────────────────────────────────────────────────
// Submit Item 
// ──────────────────────────────────────────────────────────────
async function fileRepoSubmitItem({
    operation,
    itemType,
    itemId = null,
    itemName,
    myRef = '',
    parentId = null,
    file = null,
}) {
    // Validation 01
    if (!itemName?.trim()) {
        return { success: false, code: 'Er01', message: 'Item name is required.' };
    }

    const trimmedName = itemName.trim();

    // EDIT PART
    if (operation === 'edit') {
        try {
            const item = fileRepoData.find(f => f.id === itemId);

            // Enforce folder name uniqueness within same parent
            if (item && item.type === 'Folder') {
                const duplicate = fileRepoData.some(f =>
                    f.id !== itemId &&
                    f.parentId === item.parentId &&
                    f.type === 'Folder' &&
                    f.name.trim().toLowerCase() === trimmedName.toLowerCase()
                );
                if (duplicate) {
                    return { success: false, code: 'Er10', message: `A folder named "${trimmedName}" already exists in this location.` };
                }
            }

            let finalRef = myRef.trim();
            const isItemSession = Boolean(item && (item.isSession || item.fileExtension === '.html' || /Exported session/i.test(item.myRef || '')));
            let sessionId = null;
            if (isItemSession) {
                sessionId = await getSessionIdForItem(item);
                if (sessionId) {
                    finalRef = finalRef ? `${finalRef} (Exported session ${sessionId})` : `Exported session ${sessionId}`;
                }
            }

            const res = await fetch(`/api/databank/items/${itemId}`, {
                method: 'PUT',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({
                    id: itemId,
                    name: trimmedName,
                    myRef: finalRef,
                    attachedBy: item ? item.attachedBy : '',
                    isSession: isItemSession
                })
            });
            if (!res.ok) {
                const err = await res.json().catch(() => ({}));
                return { success: false, code: 'Er02', message: err.error || 'Failed to update item.' };
            }

            // Sync the updated title and description to the main chat session database
            if (isItemSession && sessionId) {
                try {
                    await fetch(`/api/chat/session/${sessionId}`, {
                        method: 'PUT',
                        headers: { 'Content-Type': 'application/json' },
                        body: JSON.stringify({
                            title: trimmedName,
                            description: myRef.trim()
                        })
                    });
                } catch (e) {
                    console.warn("Could not sync session title/description to chat database:", e);
                }
            }

            await fileRepoLoadFromServer();
            if (typeof loadSessions === 'function') {
                await loadSessions();
            }
            return { success: true, code: 'OK01', message: 'Item updated successfully.', itemId };
        } catch (error) {
            return { success: false, code: 'Er03', message: error.message || 'Update failed.' };
        }
    }

    // ADD FOLDER
    if (operation === 'add' && itemType === 'folder') {
        if (!parentId && parentId !== 0) {
            return { success: false, code: 'Er04', message: 'Parent folder is required.' };
        }

        // Enforce folder name uniqueness within target parent
        const duplicate = fileRepoData.some(f =>
            f.parentId === parentId &&
            f.type === 'Folder' &&
            f.name.trim().toLowerCase() === trimmedName.toLowerCase()
        );
        if (duplicate) {
            return { success: false, code: 'Er10', message: `A folder named "${trimmedName}" already exists in this location.` };
        }

        try {
            const res = await fetch('/api/databank/items', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({ name: trimmedName, parentId, myRef: myRef.trim(), type: 'Folder' })
            });
            if (!res.ok) {
                const err = await res.json().catch(() => ({}));
                return { success: false, code: 'Er05', message: err.error || 'Failed to create folder.' };
            }
            const data = await res.json();
            return { success: true, code: 'OK02', message: 'Folder created successfully.', itemId: data.id };
        } catch (error) {
            return { success: false, code: 'Er06', message: error.message || 'Folder creation failed.' };
        }
    }

    // ADD FILE
    if (operation === 'add' && itemType === 'file') {
        if (!file) {
            return { success: false, code: 'Er07', message: 'File is required.' };
        }
        if (!parentId && parentId !== 0) {
            return { success: false, code: 'Er04', message: 'Parent folder is required.' };
        }
        const fd = new FormData();
        fd.append('file', file);
        fd.append('parentId', parentId);
        fd.append('name', trimmedName);
        fd.append('myRef', myRef.trim());
        try {
            const res = await fetch('/api/databank/upload', { method: 'POST', body: fd });
            if (!res.ok) {
                const err = await res.json().catch(() => ({}));
                return { success: false, code: 'Er08', message: err.error || 'File upload failed.' };
            }
            const data = await res.json();
            return { success: true, code: 'OK03', message: 'File uploaded successfully.', itemId: data.id };
        } catch (error) {
            return { success: false, code: 'Er09', message: error.message || 'File upload failed.' };
        }
    }

    return { success: false, code: 'Er99', message: 'Invalid operation.' };
}

// ─────────────
// Submit Modal
// ─────────────
async function fileRepoSubmitModal({
    operation = fileRepoEditMode ? 'edit' : 'add',
    itemType = document.getElementById('fileRepoItemType')?.value || 'folder',
    itemId = fileRepoEditItemId,
    itemName = document.getElementById('fileRepoItemName')?.value || '',
    myRef = document.getElementById('fileRepoMyRef')?.value || '',
    parentId = fileRepoCurrentParent,
    file = fileRepoSelectedFile,
    onSuccess = null,
    onError = null
} = {}) {
    const submitBtn = document.getElementById('fileRepoSubmitBtn');
    if (submitBtn && submitBtn.disabled) return;

    if (submitBtn) {
        submitBtn.disabled = true;
        submitBtn.style.opacity = '0.5';
        submitBtn.style.cursor = 'not-allowed';
    }

    try {
        const result = await fileRepoSubmitItem({ operation, itemType, itemId, itemName, myRef, parentId, file });

        if (result.success) {
            // Expand parent folder in tree after add
            if (operation === 'add' && parentId) {
                expandedState[parentId] = true;
            }
            await fileRepoLoadFromServer();
            fileRepoRenderTable();
            fileRepoCloseModal();
            showDataBankNotification(result.message);
            if (typeof onSuccess === 'function') onSuccess(result);
            return result;
        }

        // Per-code message overrides
        const errorMessages = {
            Er01: result.message,
            Er08: 'Please try uploading the file again.',
            Er10: result.message
        };

        const toNotify = ['Er01', 'Er04', 'Er07', 'Er08', 'Er10'];
        if (toNotify.includes(result.code)) {
            showDataBankNotification(errorMessages[result.code] ?? result.message, true);
        } else {
            showDataBankNotification(result.message, true);
        }

        if (typeof onError === 'function') onError(result);
        return result;
    } finally {
        if (submitBtn) {
            submitBtn.disabled = false;
            submitBtn.style.opacity = '1';
            submitBtn.style.cursor = 'pointer';
        }
    }
}



// ──────────────────────────────────────────────────────────────
// Helper: Resolve Ground-Truth Session ID
// ──────────────────────────────────────────────────────────────
async function getSessionIdForItem(item) {
    if (!item) return null;

    // 1. Primary ground-truth: read Session ID directly from the exported HTML file
    try {
        const fileRes = await fetch(`/api/databank/download/${item.id}`);
        if (fileRes.ok) {
            const htmlText = await fileRes.text();
            const htmlMatch = htmlText.match(/Session ID:\s*(\d+)/i);
            if (htmlMatch) {
                return parseInt(htmlMatch[1], 10);
            }
        }
    } catch (e) {
        console.warn("Could not read HTML file for session ID:", e);
    }

    // 2. Secondary fallback: parse from MyRef
    const match = String(item.myRef || "").match(/Exported session (\d+)/i);
    if (match) {
        return parseInt(match[1], 10);
    }

    return null;
}

// ──────────────────────────────────────────────────────────────
// Restore – confirmation prompt
// ──────────────────────────────────────────────────────────────
function fileRepoRestoreItemPrompt(itemId) {
    if (inFlightRestores.has(itemId)) return;
    const item = fileRepoData.find(f => f.id === itemId);
    if (!item || (!item.isSession && item.fileExtension !== '.html' && !/Exported session/i.test(item.myRef || ''))) return;

    const modal = document.getElementById('restoreSessionConfirmModal');
    if (modal) {
        modal.dataset.restoreId = itemId;
        modal.classList.remove('hidden');
    }
}

// ──────────────────────────────────────────────────────────────
// Restore
// ──────────────────────────────────────────────────────────────

async function fileRepoRestoreItem(itemId) {
    const item = fileRepoData.find(f => f.id === itemId);
    if (!item) return;

    if (inFlightRestores.has(itemId)) return;
    inFlightRestores.add(itemId);

    // Disable restore button in table row while moving to main chat sessions
    const btn = document.getElementById(`fileRepoRestoreBtn-${itemId}`);
    if (btn) {
        btn.disabled = true;
        btn.style.opacity = '0.3';
        btn.style.pointerEvents = 'none';
        btn.title = 'Moving to main chat sessions...';
    }

    try {
        let restoredViaItemEndpoint = false;
        try {
            const itemRestoreRes = await fetch(`/api/databank/items/${itemId}/restore`, {
                method: "POST"
            });
            if (itemRestoreRes.ok) {
                const resJson = await itemRestoreRes.json();
                if (resJson.success) {
                    restoredViaItemEndpoint = true;
                }
            }
        } catch (e) {
            // Best effort, fallback to session id restore
        }

        const sessionId = await getSessionIdForItem(item);

        if (!restoredViaItemEndpoint) {
            if (!sessionId) {
                showDataBankNotification(
                    "Could not determine the session ID.",
                    true
                );
                return;
            }

            // Sync updated title and description before restoring so the restored session has the right info
            if (item.name || item.myRef) {
                try {
                    await fetch(`/api/chat/session/${sessionId}`, {
                        method: "PUT",
                        headers: { "Content-Type": "application/json" },
                        body: JSON.stringify({
                            title: item.name || '',
                            description: fileRepoCleanDescription(item.myRef)
                        })
                    });
                } catch (e) { }
            }

            const response = await fetch(
                `/api/chat/session/${sessionId}/restore`,
                {
                    method: "POST"
                }
            );

            if (!response.ok) {
                const errorText = await response.text();
                throw new Error(
                    errorText || "Failed to restore session."
                );
            }

            const result = await response.json();
            if (!result.success) {
                throw new Error(
                    result.message || "Failed to restore session."
                );
            }

            // Remove from Session Vault upon restore
            try {
                await fetch(`/api/databank/items/${itemId}`, { method: 'DELETE' });
            } catch (e) { }
        }

        // Ensure restored session title and description are synced
        if (sessionId && (item.name || item.myRef)) {
            try {
                await fetch(`/api/chat/session/${sessionId}`, {
                    method: "PUT",
                    headers: { "Content-Type": "application/json" },
                    body: JSON.stringify({
                        title: item.name || '',
                        description: fileRepoCleanDescription(item.myRef)
                    })
                });
            } catch (e) { }
        }

        // Reload sessions & Data Bank
        if (typeof loadSessions === "function") {
            await loadSessions();
        }
        await fileRepoLoadFromServer();
        fileRepoRenderTable();

        showDataBankNotification(
            `Session "${item.name}" restored successfully.`
        );
    } catch (error) {
        console.error("Failed to restore session:", error);
        showDataBankNotification(error.message || "Failed to restore session.", true);
    } finally {
        inFlightRestores.delete(itemId);
        const btnAfter = document.getElementById(`fileRepoRestoreBtn-${itemId}`);
        if (btnAfter) {
            btnAfter.disabled = false;
            btnAfter.style.opacity = '';
            btnAfter.style.pointerEvents = '';
            btnAfter.title = 'Restore to sessions';
        }
    }
}

// ──────────────────────────────────────────────────────────────
// Download
// ──────────────────────────────────────────────────────────────
function downloadDataBankFile(itemId) {
    const userName = document.getElementById('userName')?.textContent?.trim() || '';
    const query = userName ? `?userName=${encodeURIComponent(userName)}` : '';
    window.location.href = `/api/databank/download/${itemId}${query}`;
}

function downloadDataBankPdf(itemId) {
    const userName = document.getElementById('userName')?.textContent?.trim() || '';
    const params = new URLSearchParams({ format: 'pdf' });
    if (userName) params.set('userName', userName);
    window.location.href = `/api/databank/download/${itemId}?${params.toString()}`;
}

// ──────────────────────────────────────────────────────────────
// Event Listeners
// ──────────────────────────────────────────────────────────────
function fileRepoInitializeEventListeners() {
    const searchInput = document.getElementById('tFileRepositoryGridSearch');
    if (!searchInput) return;

    if (fileRepoListenersInitialized) return;
    fileRepoListenersInitialized = true;



    const itemTypeSelect = document.getElementById('fileRepoItemType');
    if (itemTypeSelect) {
        itemTypeSelect.addEventListener('change', function (e) {
            const isFile = e.target.value === 'file';
            const fileTypeGroup = document.getElementById('fileRepoFileTypeGroup');
            if (fileTypeGroup) fileTypeGroup.style.display = isFile ? 'block' : 'none';

            const fileSelectionGroup = document.getElementById('fileRepoFileSelectionGroup');
            if (fileSelectionGroup) fileSelectionGroup.style.display = isFile ? 'block' : 'none';
        });
    }

    const fileInput = document.getElementById('fileRepo_uploadFile');
    if (fileInput) {
        fileInput.addEventListener('change', function (e) {
            const file = e.target.files[0];
            if (!file) return;
            fileRepoSelectedFile = file;

            const label = document.getElementById('FileRepo_UploadedFileName');
            if (label) label.textContent = file.name;

            const titleInput = document.getElementById('fileRepoItemName');
            if (titleInput && !titleInput.value.trim()) {
                titleInput.value = file.name;
            }
        });
    }

    if (searchInput) {
        searchInput.addEventListener('input', function (e) {
            fileRepoRenderTable(e.target.value);
        });
    }

    // Enter key submission in Add / Edit item modal
    const itemNameInput = document.getElementById('fileRepoItemName');
    const myRefInput = document.getElementById('fileRepoMyRef');
    const handleEnterSubmit = (e) => {
        if (e.key === 'Enter') {
            e.preventDefault();
            fileRepoSubmitModal();
        }
    };
    itemNameInput?.addEventListener('keydown', handleEnterSubmit);
    myRefInput?.addEventListener('keydown', handleEnterSubmit);

    // ── Restore confirmation modal ──────────────────────────
    const restoreSessionConfirmModal = document.getElementById('restoreSessionConfirmModal');
    const confirmRestoreSessionBtn = document.getElementById('confirmRestoreSessionBtn');
    const cancelRestoreSessionBtn = document.getElementById('cancelRestoreSessionBtn');

    cancelRestoreSessionBtn?.addEventListener('click', () => {
        restoreSessionConfirmModal?.classList.add('hidden');
        if (restoreSessionConfirmModal) delete restoreSessionConfirmModal.dataset.restoreId;
    });

    confirmRestoreSessionBtn?.addEventListener('click', async () => {
        const id = parseInt(restoreSessionConfirmModal?.dataset.restoreId, 10);
        if (isNaN(id)) {
            restoreSessionConfirmModal?.classList.add('hidden');
            return;
        }

        const originalText = confirmRestoreSessionBtn.textContent;
        confirmRestoreSessionBtn.disabled = true;
        confirmRestoreSessionBtn.textContent = 'Restoring...';
        confirmRestoreSessionBtn.style.opacity = '0.5';
        confirmRestoreSessionBtn.style.cursor = 'not-allowed';
        if (cancelRestoreSessionBtn) {
            cancelRestoreSessionBtn.disabled = true;
            cancelRestoreSessionBtn.style.pointerEvents = 'none';
        }

        try {
            await fileRepoRestoreItem(id);
        } finally {
            confirmRestoreSessionBtn.disabled = false;
            confirmRestoreSessionBtn.textContent = originalText;
            confirmRestoreSessionBtn.style.opacity = '';
            confirmRestoreSessionBtn.style.cursor = '';
            if (cancelRestoreSessionBtn) {
                cancelRestoreSessionBtn.disabled = false;
                cancelRestoreSessionBtn.style.pointerEvents = '';
            }
            restoreSessionConfirmModal?.classList.add('hidden');
            if (restoreSessionConfirmModal) delete restoreSessionConfirmModal.dataset.restoreId;
        }
    });
}

// ──────────────────────────────────────────────────────────────
// Drag
// ──────────────────────────────────────────────────────────────
function makeDataBankDraggable() {
    const handle = document.getElementById('modFileRepositoryMovable');
    const win = document.querySelector('#modFileRepository .fileRepo-window');
    if (!handle || !win) return;
    handle.style.cursor = 'move';
    handle.onmousedown = function (e) {
        if (e.target.closest('button')) return;
        const rect = win.getBoundingClientRect();
        const startX = e.clientX, startY = e.clientY;
        const initLeft = rect.left, initTop = rect.top;
        win.style.position = 'fixed';
        win.style.left = initLeft + 'px';
        win.style.top = initTop + 'px';
        win.style.margin = '0';
        win.style.transform = 'none';

        function onMove(e) {
            e.preventDefault();
            win.style.left = (initLeft + e.clientX - startX) + 'px';
            win.style.top = Math.max(0, initTop + e.clientY - startY) + 'px';
        }
        function onUp() {
            document.removeEventListener('mousemove', onMove);
            document.removeEventListener('mouseup', onUp);
        }
        document.addEventListener('mousemove', onMove);
        document.addEventListener('mouseup', onUp);
    };
}

// // ──────────────────────────────────────────────────────────────
// // Open / Close
// // ──────────────────────────────────────────────────────────────
// async function openDataBank() {
//     let modal = document.getElementById('modFileRepository');
//     if (!modal) {
//         try {
//             const res = await fetch('/data-bank.html', { cache: 'no-store' });
//             const text = await res.text();
//             const doc = new DOMParser().parseFromString(text, 'text/html');

//             const modalElem = doc.getElementById('modFileRepository');
//             const addModalElem = doc.getElementById('fileRepoAddModal');
//             const delModalElem = doc.getElementById('mdConfDelFileRepo');

//             if (modalElem) document.body.appendChild(modalElem);
//             if (addModalElem) document.body.appendChild(addModalElem);
//             if (delModalElem) document.body.appendChild(delModalElem);

//             fileRepoInitializeEventListeners();
//             modal = document.getElementById('modFileRepository');
//         } catch (e) {
//             console.error("Failed to load data-bank.html:", e);
//             return;
//         }
//     }
//     if (!modal) return;
//     modal.style.display = 'flex';
//     await fileRepoLoadFromServer();
//     fileRepoRenderTable();
//     makeDataBankDraggable();
// }

// function closeDataBank() {
//     const modal = document.getElementById('modFileRepository');
//     if (modal) modal.style.display = 'none';
// }

// // ──────────────────────────────────────────────────────────────
// // Boot
// // ──────────────────────────────────────────────────────────────
// document.addEventListener("DOMContentLoaded", async () => {
//     fileRepoInitializeEventListeners();
//     makeDataBankDraggable();
//     if (document.getElementById('fileRepoTableBody')) {
//         await fileRepoLoadFromServer();
//         fileRepoRenderTable();
//     }
// });



// ──────────────────────────────────────────────────────────────
// Open / Close
// ──────────────────────────────────────────────────────────────

async function openDataBank() {
    let modal = document.getElementById('modFileRepository');

    if (!modal) {
        try {
            const res = await fetch('/data-bank.html', { cache: 'no-store' });
            const text = await res.text();

            const doc =
                new DOMParser().parseFromString(text, 'text/html');

            const modalElem =
                doc.getElementById('modFileRepository');

            const addModalElem =
                doc.getElementById('fileRepoAddModal');

            const delModalElem =
                doc.getElementById('mdConfDelFileRepo');

            if (modalElem)
                document.body.appendChild(modalElem);

            if (addModalElem)
                document.body.appendChild(addModalElem);

            if (delModalElem)
                document.body.appendChild(delModalElem);

            fileRepoInitializeEventListeners();

            modal =
                document.getElementById('modFileRepository');

        } catch (e) {

            console.error(
                "Failed to load data-bank.html:",
                e
            );

            return;
        }
    }

    if (!modal)
        return;

    modal.style.display = 'flex';

    const searchInput = document.getElementById('tFileRepositoryGridSearch');
    if (searchInput) searchInput.value = '';

    await fileRepoLoadFromServer();

    fileRepoRenderTable();

    makeDataBankDraggable();
}


function closeDataBank() {

    const modal =
        document.getElementById('modFileRepository');

    if (modal)
        modal.style.display = 'none';
}


// ──────────────────────────────────────────────────────────────
// Boot
// ──────────────────────────────────────────────────────────────

document.addEventListener("DOMContentLoaded", async () => {

    // Data Bank button
    const dataBankBtn =
        document.getElementById("dataBankBtn");

    if (dataBankBtn) {

        dataBankBtn.addEventListener(
            "click",
            openDataBank
        );

    } else {

        console.error(
            "Data Bank button (#dataBankBtn) not found."
        );
    }


    // Existing initialization
    fileRepoInitializeEventListeners();

    makeDataBankDraggable();

    if (document.getElementById('fileRepoTableBody')) {

        await fileRepoLoadFromServer();

        fileRepoRenderTable();

    }

});