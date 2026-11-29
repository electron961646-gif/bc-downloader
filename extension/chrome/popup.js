const api = globalThis.browser || chrome;
const DEFAULTS = { enabled: true, port: 9614, showButton: true };
const $ = (id) => document.getElementById(id);
let tab;

function formatSize(bytes) {
  if (!bytes) return "";
  const units = ["B", "KB", "MB", "GB"];
  let i = 0;
  while (bytes >= 1024 && i < units.length - 1) { bytes /= 1024; i++; }
  return `${bytes.toFixed(bytes >= 10 || i === 0 ? 0 : 1)} ${units[i]}`;
}

async function checkApp() {
  $("status").textContent = "Checking…";
  $("status").className = "status";
  const ok = await api.runtime.sendMessage({ type: "ping" });
  $("status").textContent = ok ? "Connected to A-Z Downloader" : "The app is not running. Downloads stay in the browser.";
  $("status").className = "status " + (ok ? "ok" : "bad");
  $("pageVideo").disabled = !ok || !tab || !/^https?:/i.test(tab.url || "");
}

async function send(url, options, button) {
  button.disabled = true;
  const ok = await api.runtime.sendMessage({ type: "send", url, options });
  button.textContent = ok ? "Sent ✓" : "Failed";
  if (ok) setTimeout(() => window.close(), 600);
  else button.disabled = false;
}

async function showDetected() {
  const list = await api.runtime.sendMessage({ type: "detected", tabId: tab.id });
  const ul = $("detected");
  ul.textContent = "";
  if (!list || list.length === 0) {
    const li = document.createElement("li");
    li.className = "empty";
    li.textContent = "Nothing yet. Start playing the video, then open this again.";
    ul.appendChild(li);
    return;
  }
  for (const entry of list.slice().reverse()) {
    const li = document.createElement("li");
    const info = document.createElement("div");
    info.className = "info";
    const kind = document.createElement("div");
    kind.className = "kind";
    kind.textContent = entry.kind + (entry.size ? " · " + formatSize(entry.size) : "");
    const url = document.createElement("div");
    url.className = "url";
    url.textContent = entry.url;
    url.title = entry.url;
    info.append(kind, url);
    const button = document.createElement("button");
    button.textContent = "Download";
    const ref = (entry.page && !entry.page.endsWith("/")) ? entry.page : (tab.url || entry.page);
    button.addEventListener("click", () =>
      send(entry.url, { media: entry.media, referrer: ref, title: tab.title }, button));
    li.append(info, button);
    ul.appendChild(li);
  }
}

async function checkPermission() {
  const all = { origins: ["<all_urls>"] };
  if (!api.permissions || (await api.permissions.contains(all))) return;
  $("grant").style.display = "block";
  $("grant").addEventListener("click", async () => {
    if (await api.permissions.request(all)) $("grant").style.display = "none";
  });
}

(async () => {
  [tab] = await api.tabs.query({ active: true, currentWindow: true });
  const cfg = await api.storage.local.get(DEFAULTS);
  $("enabled").checked = cfg.enabled;
  $("showButton").checked = cfg.showButton;
  $("showButton").addEventListener("change", () => api.storage.local.set({ showButton: $("showButton").checked }));
  $("port").value = cfg.port;
  $("pageVideo").addEventListener("click", (e) => send(tab.url, { media: true, title: tab.title }, e.target));
  $("enabled").addEventListener("change", () => api.storage.local.set({ enabled: $("enabled").checked }));
  $("port").addEventListener("change", () => {
    const port = Number($("port").value);
    if (port >= 1024 && port <= 65535) api.storage.local.set({ port }).then(checkApp);
  });
  checkPermission();
  await checkApp();
  if (tab) await showDetected();
})();
