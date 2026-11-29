// Hands browser downloads, links and page videos to the A-Z Downloader app on 127.0.0.1.
// Works in Chrome/Edge (service worker) and Firefox (event page). If the app is not running,
// downloads are left to the browser as usual.

const api = globalThis.browser || chrome;
const DEFAULTS = { enabled: true, port: 9614 };
const MAX_PER_TAB = 30;

// URLs we gave back to the browser after the app refused them; don't intercept those again.
const passThrough = new Set();

async function config() {
  return api.storage.local.get(DEFAULTS);
}

// Returns {ok, data} from the app, or {ok: false, notRunning: true} when it can't be reached.
// The app only takes orders from an extension it has paired with: the first time it answers "not paired",
// we ask it to pair (the user approves in the app), keep the token, and retry once.
async function requestApp(path, body, timeoutMs = 1500) {
  let r = await requestOnce(path, body, timeoutMs);
  if (r.status === 401 && r.data && r.data.pair && (await pairWithApp())) r = await requestOnce(path, body, timeoutMs);
  return r;
}

async function requestOnce(path, body, timeoutMs) {
  const { port, token } = await api.storage.local.get({ ...DEFAULTS, token: "" });
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), timeoutMs);
  try {
    const headers = { "X-AZDL": "1", "Content-Type": "application/json" };
    if (token) headers["X-AZDL-Token"] = token;
    const response = await fetch(`http://127.0.0.1:${port}${path}`, {
      method: body ? "POST" : "GET",
      headers,
      body: body ? JSON.stringify(body) : undefined,
      signal: controller.signal,
    });
    let data = null;
    try { data = await response.json(); } catch (e) { /* empty body */ }
    return { ok: response.ok, status: response.status, data };
  } catch (e) {
    // AbortError means our own timeout fired; anything else means the app couldn't be reached.
    return { ok: false, timedOut: e && e.name === "AbortError", notRunning: !(e && e.name === "AbortError") };
  } finally {
    clearTimeout(timer);
  }
}

// One pairing request at a time; the app shows a Yes/No prompt, so allow time for the user to answer.
let pairing = null;
function pairWithApp() {
  if (!pairing) {
    pairing = requestOnce("/pair", {}, 120000).then(async (r) => {
      if (r.ok && r.data && r.data.token) {
        await api.storage.local.set({ token: r.data.token });
        return true;
      }
      return false;
    }).finally(() => { pairing = null; });
  }
  return pairing;
}

// The app ships the extension files: when the app updates itself, the files on disk are newer than the
// running extension. Reloading picks them up (works for unpacked / developer-mode installs).
function newerVersion(a, b) {
  const pa = String(a || "").split(".").map(Number), pb = String(b || "").split(".").map(Number);
  for (let i = 0; i < Math.max(pa.length, pb.length); i++) {
    const x = pa[i] || 0, y = pb[i] || 0;
    if (x !== y) return x > y;
  }
  return false;
}

let reloadScheduled = false;
function checkSelfUpdate(data) {
  try {
    if (!data || reloadScheduled) return;
    const onDisk = globalThis.browser ? data.extFirefox : data.extChrome;
    const running = api.runtime.getManifest().version;
    if (onDisk && newerVersion(onDisk, running)) {
      reloadScheduled = true;
      setTimeout(() => api.runtime.reload(), 1500);
    }
  } catch (e) {}
}

async function pingApp() {
  const r = await requestApp("/ping");
  if (r.ok) checkSelfUpdate(r.data);
  return r;
}

try {
  if (api.alarms) {
    api.alarms.create("azdl-check", { periodInMinutes: 60 });
    api.alarms.onAlarm.addListener((a) => { if (a.name === "azdl-check") pingApp(); });
  }
  if (api.runtime.onStartup) api.runtime.onStartup.addListener(() => pingApp());
  setTimeout(() => pingApp().catch(() => {}), 3000);
} catch (e) {}

async function callApp(path, body) {
  return (await requestApp(path, body)).ok;
}

const CHROME_UA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/142.0.0.0 Safari/537.36";

function cleanUserAgent(ua) {
  if (!ua || /Edg\/|Edge\/|OPR\//i.test(ua)) return CHROME_UA;
  return ua;
}

// Qualities for the on-video menu. yt-dlp needs a few seconds to read the page; cap it so the menu
// never spins forever when a site is slow or unsupported.
async function videoFormats(url, referrer) {
  // First a quick check that the app is there and this browser is allowed, so the menu never spins for
  // minutes when the app is closed, restarting after an update, or waiting for the user to allow pairing.
  const ping = await requestOnce("/ping", null, 4000);
  if (!ping.ok) return { notRunning: true, error: "A-Z Downloader isn't running (or is restarting after an update). Start it, then click Download again." };
  checkSelfUpdate(ping.data);
  if (ping.data && ping.data.paired === false) {
    pairWithApp();
    return { error: "Allow this browser: A-Z Downloader just opened a window asking to connect. Click Yes there, then click Download again." };
  }
  // Only the cookies the browser itself would send to this address; never another site's.
  const cookies = await cookiesFor(url);
  const r = await requestApp("/formats", {
    url,
    referrer: referrer || "",
    cookies,
    userAgent: cleanUserAgent(navigator.userAgent),
  }, 150000);
  if (r.ok && r.data) return r.data;
  if (r.timedOut) return { error: "Timed out reading this page.", timedOut: true };
  return { error: r.data && r.data.error, notRunning: !!r.notRunning };
}

// getAll({url}) already applies the browser's own matching rules (parent-domain cookies included),
// so this is exactly what the browser would send to that address.
async function cookieHeader(url) {
  try {
    const cookies = await api.cookies.getAll({ url });
    return cookies ? cookies.map((c) => `${c.name}=${c.value}`).join("; ") : "";
  } catch (e) {
    return "";
  }
}

// Google sites (Drive, YouTube) use several domains for one sign-in (google.com, googleapis.com,
// youtube.com). For those, hand the app a full cookie file with the real domains instead of one header.
const GOOGLE_HOST = /(^|\.)(google\.com|googleapis\.com|googleusercontent\.com|youtube\.com|youtu\.be|youtube-nocookie\.com)$/i;

async function cookieJar(url) {
  let host = "";
  try { host = new URL(url).hostname; } catch (e) { return ""; }
  if (!GOOGLE_HOST.test(host)) return "";
  const domains = ["google.com", "googleapis.com", "googleusercontent.com", "youtube.com"];
  const lines = ["# Netscape HTTP Cookie File"];
  const seen = new Set();
  for (const d of domains) {
    let list = [];
    try { list = await api.cookies.getAll({ domain: d }); } catch (e) {}
    for (const c of list || []) {
      const key = c.domain + "|" + c.path + "|" + c.name;
      if (seen.has(key) || /[\t\r\n]/.test(c.name + c.value)) continue;
      seen.add(key);
      const domain = c.hostOnly ? c.domain.replace(/^\./, "") : (c.domain.startsWith(".") ? c.domain : "." + c.domain);
      const exp = c.expirationDate ? Math.floor(c.expirationDate) : Math.floor(Date.now() / 1000) + 86400;
      lines.push([domain, c.hostOnly ? "FALSE" : "TRUE", c.path || "/", c.secure ? "TRUE" : "FALSE", exp, c.name, c.value].join("\t"));
    }
  }
  return lines.length > 1 ? lines.join("\n") + "\n" : "";
}

async function cookiesFor(url) {
  return (await cookieJar(url)) || (await cookieHeader(url));
}

async function sendToApp(url, options = {}) {
  const cookies = options.cookies || await cookiesFor(url);
  return callApp("/add", {
    url,
    referrer: options.referrer || "",
    filename: options.filename || "",
    title: options.title || "",
    media: !!options.media,
    // A download the browser itself started: always a file, whatever site it comes from.
    download: options.download || undefined,
    mime: options.mime || undefined,
    choice: options.choice || undefined,
    audioUrl: options.audioUrl || undefined,
    cookies,
    userAgent: cleanUserAgent(navigator.userAgent),
  });
}

function baseName(path) {
  return path ? path.split(/[\\/]/).pop() : "";
}

// ------------------------------------------------------------------ browser downloads

api.downloads.onCreated.addListener(async (item) => {
  const url = item.finalUrl || item.url;
  if (!/^(https?|ftp):/i.test(url) || item.state !== "in_progress") return;
  if (passThrough.delete(url)) return;

  const { enabled } = await config();
  if (!enabled) return;
  if (!(await pingApp()).ok) return; // app not running: let the browser handle it

  // Pause rather than cancel: if the app turns the link down, the browser's own download resumes
  // with its referrer, POST data and one-time tokens intact.
  await api.downloads.pause(item.id).catch(() => {});
  // The browser has already decided this is a file to save (often before it knows the file name), so the
  // app must not treat it as a video page just because it's on a video site (LinkedIn Learning exercise files).
  const ok = await sendToApp(url, { referrer: item.referrer, filename: baseName(item.filename), download: true, mime: item.mime });
  if (ok) {
    await api.downloads.cancel(item.id).catch(() => {});
    await api.downloads.erase({ id: item.id }).catch(() => {});
  } else {
    const resumed = await api.downloads.resume(item.id).then(() => true, () => false);
    if (!resumed) {
      passThrough.add(url);
      api.downloads.download({ url });
    }
  }
});

// ------------------------------------------------------------------ video detection

const STREAM_TYPES = /mpegurl|dash\+xml/i;
const MEDIA_TYPES = /^(video|audio)\//i;

function header(details, name) {
  const h = (details.responseHeaders || []).find((x) => x.name.toLowerCase() === name);
  return h ? h.value || "" : "";
}

function totalSize(details) {
  const range = header(details, "content-range").match(/\/(\d+)$/);
  if (range) return Number(range[1]);
  return Number(header(details, "content-length")) || 0;
}

function cleanMediaUrl(rawUrl) {
  try {
    const u = new URL(rawUrl);
    if (u.searchParams.has("bytestart") || u.searchParams.has("byteend")) {
      u.searchParams.delete("bytestart");
      u.searchParams.delete("byteend");
      return u.toString();
    }
  } catch (e) {}
  return rawUrl;
}

// Meta's CDN (Facebook, Instagram, Threads) serves video and audio as separate DASH files. Each URL carries
// "efg", base64 JSON naming the post's video id, the asset both tracks belong to, and the track type
// ({"vencode_tag":"dash_vp9-basic-gen2_720p","video_id":119...,"xpv_asset_id":628...}).
const META_CDN = /(^|\.)(fbcdn\.net|cdninstagram\.com)$/i;

function metaInfo(rawUrl) {
  try {
    const u = new URL(rawUrl);
    if (!META_CDN.test(u.hostname)) return null;
    const efg = u.searchParams.get("efg");
    if (!efg) return { asset: "", track: "" };
    let b64 = efg.replace(/-/g, "+").replace(/_/g, "/");
    while (b64.length % 4) b64 += "=";
    // Ids are 15-19 digits: keep them as strings, JSON numbers would lose precision.
    const text = atob(b64).replace(/"(video_id|xpv_asset_id|ig_media_id|media_id)":(\d+)/g, '"$1":"$2"');
    const j = JSON.parse(text);
    const tag = String(j.vencode_tag || "");
    const track = /audio/i.test(tag) ? "audio" : /dash|vp9|av1|h264|avc|video|_\d{3,4}p/i.test(tag) ? "video" : "";
    const progressive = /progressive/i.test(tag);
    const quality = Number((tag.match(/(\d{3,4})p/) || [])[1]) || 0;
    return {
      videoId: j.video_id ? String(j.video_id) : "",
      igMediaId: j.ig_media_id ? String(j.ig_media_id) : (j.media_id ? String(j.media_id) : ""),
      asset: j.xpv_asset_id ? String(j.xpv_asset_id) : "",
      track: progressive ? "both" : track,
      quality,
      bitrate: Number(j.bitrate) || 0,
    };
  } catch (e) { return null; }
}

async function detectedFor(tabId) {
  const key = "tab:" + tabId;
  const data = await api.storage.session.get(key);
  return data[key] || [];
}

// Requests arrive in bursts; run one update per tab at a time so concurrent read-modify-writes
// of storage.session don't overwrite each other's entries.
const rememberQueue = new Map();

function remember(tabId, entry) {
  const previous = rememberQueue.get(tabId) || Promise.resolve();
  const next = previous.then(() => rememberNow(tabId, entry)).catch(() => {});
  rememberQueue.set(tabId, next);
  next.then(() => { if (rememberQueue.get(tabId) === next) rememberQueue.delete(tabId); });
  return next;
}

async function rememberNow(tabId, entry) {
  const key = "tab:" + tabId;
  const list = await detectedFor(tabId);
  const existing = list.find((e) => e.url === entry.url);
  if (existing) {
    // Players fetch the same file in many ranges; keep the newest time so "what is playing now" is known.
    if (entry.size > existing.size) existing.size = entry.size;
    if (entry.t - (existing.t || 0) > 2000 || entry.size > existing.size) {
      existing.t = entry.t;
      await api.storage.session.set({ [key]: list });
    }
    return;
  }
  list.push(entry);
  await api.storage.session.set({ [key]: list.slice(-MAX_PER_TAB) });
  api.action.setBadgeBackgroundColor({ tabId, color: "#0969da" }).catch(() => {});
  api.action.setBadgeText({ tabId, text: String(Math.min(list.length, 99)) }).catch(() => {});
  api.tabs.sendMessage(tabId, { type: "mediaDetected", entry }).catch(() => {});
}

async function forget(tabId) {
  await api.storage.session.remove("tab:" + tabId);
  api.action.setBadgeText({ tabId, text: "" }).catch(() => {});
}

const playingWrite = new Map();
function notePlaying(tabId, url) {
  try {
    const u = new URL(url);
    const now = Date.now();
    if (now - (playingWrite.get(tabId) || 0) < 1500) return;
    playingWrite.set(tabId, now);
    const info = { id: u.searchParams.get("id") || "", driveid: u.searchParams.get("driveid") || u.searchParams.get("docid") || "", host: u.hostname, t: now };
    api.storage.session.set({ ["playing:" + tabId]: info }).catch(() => {});
  } catch (e) {}
}

api.webRequest.onHeadersReceived.addListener(
  (details) => {
    if (details.tabId < 0 || details.statusCode >= 400) return;
    const url = details.url;
    if (!/^https?:/i.test(url)) return;
    if (/\/videoplayback\?/i.test(url)) notePlaying(details.tabId, url);
    const type = header(details, "content-type");
    const path = url.split("?")[0].toLowerCase();

    // The page (or embedded player) that asked for it: servers often check it as the referrer.
    const page = details.initiator || details.documentUrl || "";
    if (STREAM_TYPES.test(type) || /\.(m3u8|mpd)$/.test(path)) {
      const kind = /\.mpd$/.test(path) || /dash/i.test(type) ? "DASH stream" : "HLS stream";
      remember(details.tabId, { url, kind, size: 0, media: true, page, t: Date.now() });
      return;
    }
    // Whole video/audio files or video streams using byte ranges (Facebook, Instagram, Twitter/X, TikTok).
    if (MEDIA_TYPES.test(type) && !/\.(ts|m4s|aac)$/.test(path)) {
      const cleanUrl = cleanMediaUrl(url);
      const size = totalSize(details);
      if (size >= 128 * 1024 || size === 0 || /[?&](bytestart|range)=/i.test(url)) {
        const rawKind = type.split(";")[0].toLowerCase();
        let kind = "Video file";
        if (rawKind.includes("mp4")) kind = "MP4 Video";
        else if (rawKind.includes("webm")) kind = "WebM Video";
        else if (rawKind.startsWith("audio/")) kind = "Audio file";
        const meta = metaInfo(cleanUrl);
        if (meta) {
          if (meta.track === "audio" || rawKind.startsWith("audio/")) { meta.track = "audio"; kind = "Audio track"; }
          else if (meta.track === "video") kind = (meta.quality ? meta.quality + "p " : "") + "video track (no sound)";
        }
        remember(details.tabId, { url: cleanUrl, kind, size, media: false, page, meta, t: Date.now() });
      }
    }
  },
  { urls: ["<all_urls>"], types: ["media", "xmlhttprequest", "other", "object"] },
  ["responseHeaders"]
);

api.tabs.onUpdated.addListener((tabId, change) => {
  if (change.url) forget(tabId);
});
api.tabs.onRemoved.addListener((tabId) => forget(tabId));

// Messages from the popup.
api.runtime.onMessage.addListener((message, sender, reply) => {
  (async () => {
    if (message.type === "detected") reply(await detectedFor(message.tabId));
    else if (message.type === "ping") {
      const r = await pingApp();
      // Opening the popup is a good moment to pair: the app asks the user once.
      if (r.ok && r.data && r.data.paired === false) pairWithApp();
      reply(r.ok);
    }
    else if (message.type === "send") reply(await sendToApp(message.url, message.options));
    // From the "Download this video" button on pages. When the button sits in a cross-origin player
    // iframe, the frame URL often isn't the watchable page; fall back to the tab's own URL.
    else if (message.type === "formats") {
      const tabUrl = sender.tab && sender.tab.url;
      // Google Drive plays files inside a youtube.googleapis.com frame: the Drive page itself (with the
      // google.com sign-in) is what yt-dlp needs, so ask about the tab first.
      if (tabUrl && /^https:\/\/(drive|docs)\.google\.com\/(file|open|uc)/i.test(tabUrl) && tabUrl !== message.url) {
        const viaDrive = await videoFormats(tabUrl, message.referrer);
        if (viaDrive && viaDrive.options && viaDrive.options.length) { viaDrive.pageUrl = tabUrl; reply(viaDrive); return; }
      }
      let answer = await videoFormats(message.url, message.referrer);
      if ((!answer || !answer.options || !answer.options.length) && !answer.notRunning
          && tabUrl && tabUrl !== message.url && /^https?:/i.test(tabUrl)) {
        const viaTab = await videoFormats(tabUrl, message.referrer);
        if (viaTab && viaTab.options && viaTab.options.length) { viaTab.pageUrl = tabUrl; answer = viaTab; }
      }
      reply(answer);
    }
    else if (message.type === "download") reply(await sendToApp(message.url, { media: true, title: message.title, choice: message.choice, referrer: message.referrer, audioUrl: message.audioUrl }));
    else if (message.type === "file") reply(await sendToApp(message.url, { referrer: message.referrer }));
    else if (message.type === "detectedHere") reply(sender.tab ? await detectedFor(sender.tab.id) : []);
    else if (message.type === "drivePlayback") {
      pingApp().catch(() => {});
      const entry = parsePlayback(message.text, message.url);
      if (entry && !entry.id) entry.id = driveIdFrom(message.page) || driveIdFrom(sender.tab && sender.tab.url);
      if (entry && sender.tab) await rememberDrive(sender.tab.id, entry);
      reply(!!entry);
    }
    else if (message.type === "driveFormats") {
      let hints = message.hints || [];
      // The button may sit inside the player frame: the file name is shown by the top page.
      if (sender.tab && sender.frameId) {
        try {
          const top = await api.tabs.sendMessage(sender.tab.id, { type: "headerTitles" }, { frameId: 0 });
          if (Array.isArray(top)) hints = top.concat(hints);
        } catch (e) {}
      }
      reply(sender.tab ? await driveFormats(sender.tab.id, message.docid || driveIdFrom(sender.tab.url), hints, !!message.requireTitle) : null);
    }
    else if (message.type === "driveViaTop") {
      // The button sits in the player frame: let the top Drive page (header, file list, sign-in) decide.
      let answer = null;
      try { answer = await api.tabs.sendMessage(sender.tab.id, { type: "driveLookup", docid: message.docid || "" }, { frameId: 0 }); } catch (e) {}
      reply(answer);
    }
    else if (message.type === "driveFormatsFor") reply(sender.tab ? await driveFormatsFor(sender.tab.id, message.id) : null);
    else if (message.type === "driveRequest") reply(sender.tab ? await driveRequestInfo(sender.tab.id, message.docid) : null);
    else if (message.type === "tabUrl") reply(sender.tab ? sender.tab.url : "");
    else if (message.type === "driveDownload") {
      const o = message.option || {};
      const title = message.title || "Google Drive video";
      const referrer = "https://drive.google.com/";
      const cookies = await cookiesFor(o.url);
      reply(await sendToApp(o.url, {
        media: true, title, referrer, cookies, audioUrl: o.kind === "pair" ? o.audioUrl : undefined,
        choice: { label: o.label, format: "player", container: o.kind === "audio" ? undefined : "mp4", audioFormat: o.kind === "audio" ? "m4a" : undefined },
      }));
    }
  })();
  return true; // async reply
});

// ------------------------------------------------------------------ Google Drive (IDM-style capture)

const ITAG_HEIGHT = { 5: 240, 6: 270, 17: 144, 18: 360, 22: 720, 34: 360, 35: 480, 36: 240, 37: 1080, 38: 3072, 43: 360, 44: 480, 45: 720, 46: 1080, 59: 480, 78: 480 };

function findKey(obj, key, depth = 0) {
  if (!obj || typeof obj !== "object" || depth > 8) return undefined;
  if (Object.prototype.hasOwnProperty.call(obj, key)) return obj[key];
  for (const k of Object.keys(obj)) {
    const v = findKey(obj[k], key, depth + 1);
    if (v !== undefined) return v;
  }
  return undefined;
}

function driveIdFrom(text) {
  const m = String(text || "").match(/(?:\/file\/d\/|\/media\/|[?&](?:docid|id)=)([\w-]{20,})/);
  return m ? m[1] : "";
}

// Turns the player's playback answer into a list of streams (progressive = video with sound in one file).
function parsePlayback(text, url) {
  text = String(text || "").replace(/^\)\]\}'\s*/, "");
  const entry = { id: driveIdFrom(url), title: "", duration: 0, progressive: [], videos: [], audios: [], t: Date.now() };
  if (/fmt_stream_map/.test(text) && !/^\s*[\[{]/.test(text)) {
    const q = new URLSearchParams(text);
    entry.id = entry.id || q.get("docid") || "";
    entry.title = q.get("title") || "";
    entry.duration = Number(q.get("length_seconds")) || 0;
    for (const part of (q.get("fmt_stream_map") || "").split(",")) {
      const i = part.indexOf("|");
      const u = part.slice(i + 1);
      if (i > 0 && /^https?:/i.test(u)) entry.progressive.push({ url: u, height: ITAG_HEIGHT[Number(part.slice(0, i))] || 0, size: 0, mime: "video/mp4", vcodec: "", acodec: "mp4a" });
    }
    return entry;
  }
  let j;
  try { j = JSON.parse(text); } catch (e) { return null; }
  const meta = findKey(j, "mediaMetadata") || {};
  entry.title = meta.title || findKey(j, "title") || "";
  entry.duration = parseFloat(String(meta.duration || "0").replace(/s$/, "")) || 0;
  entry.id = entry.id || meta.id || findKey(j, "docId") || findKey(j, "videoId") || "";
  const fsd = findKey(j, "formatStreamingData") || {};
  const map = (f) => {
    const m = f.transcodeMetadata || f;
    const mime = String(m.mimeType || f.mimeType || "");
    return {
      url: f.url, mime,
      height: Number(m.height) || ITAG_HEIGHT[Number(f.itag)] || 0,
      width: Number(m.width) || 0,
      size: Number(m.contentLength || f.contentLength) || 0,
      vcodec: String(m.videoCodecString || (/^video\//.test(mime) ? mime : "")),
      acodec: String(m.audioCodecString || (/^audio\//.test(mime) ? mime : "")),
      bitrate: Number(m.bitrate || f.bitrate) || 0,
    };
  };
  for (const f of fsd.progressiveTranscodes || []) if (f && f.url) entry.progressive.push(map(f));
  for (const f of fsd.adaptiveTranscodes || []) {
    if (!f || !f.url) continue;
    const x = map(f);
    if (/^audio\//i.test(x.mime) || (!x.height && x.acodec)) entry.audios.push(x);
    else entry.videos.push(x);
  }
  // Older/other players: YouTube-style streamingData.
  const sd = findKey(j, "streamingData");
  if (sd && !entry.progressive.length && !entry.videos.length) {
    for (const f of sd.formats || []) if (f.url) entry.progressive.push({ url: f.url, height: f.height || 0, size: Number(f.contentLength) || 0, mime: f.mimeType || "", vcodec: f.mimeType || "", acodec: "mp4a" });
    for (const f of sd.adaptiveFormats || []) {
      if (!f.url) continue;
      const x = { url: f.url, height: f.height || 0, size: Number(f.contentLength) || 0, mime: f.mimeType || "", vcodec: /^video/.test(f.mimeType) ? f.mimeType : "", acodec: /^audio/.test(f.mimeType) ? f.mimeType : "", bitrate: f.bitrate || 0 };
      (x.acodec ? entry.audios : entry.videos).push(x);
    }
  }
  return entry.progressive.length || entry.videos.length ? entry : null;
}

async function driveStore(tabId) {
  const key = "drive:" + tabId;
  return (await api.storage.session.get(key))[key] || {};
}

async function rememberDrive(tabId, entry) {
  if (!entry || tabId < 0) return;
  const key = "drive:" + tabId;
  const store = await driveStore(tabId);
  store[entry.id || ("x" + entry.t)] = entry;
  const ids = Object.keys(store).sort((a, b) => store[b].t - store[a].t).slice(0, 8);
  const trimmed = {};
  for (const id of ids) trimmed[id] = store[id];
  await api.storage.session.set({ [key]: trimmed });
  api.action.setBadgeBackgroundColor({ tabId, color: "#1a7f37" }).catch(() => {});
  api.action.setBadgeText({ tabId, text: "▼" }).catch(() => {});
}

// The player's own request for the stream list (address + sign-in headers), so it can be asked again later.
api.webRequest.onSendHeaders.addListener(
  (details) => {
    if (details.tabId < 0 || details.method !== "GET") return;
    const id = driveIdFrom(details.url);
    if (!id) return;
    const headers = {};
    for (const h of details.requestHeaders || []) {
      if (/^(authorization|x-goog-[\w-]+|x-client-data|x-server-timeout)$/i.test(h.name)) headers[h.name] = h.value;
    }
    const key = "drivereq:" + details.tabId;
    api.storage.session.get(key).then((d) => {
      const all = d[key] || {};
      all[id] = { url: details.url, headers, t: Date.now() };
      return api.storage.session.set({ [key]: all });
    }).catch(() => {});
  },
  { urls: ["*://content-workspacevideo-pa.googleapis.com/*", "*://*.googleapis.com/*/drive/media/*"] },
  ["requestHeaders", "extraHeaders"].filter((x) => x !== "extraHeaders" || !globalThis.browser)
);

const fmtSize = (b) => b ? b : 0;

function driveOptions(entry) {
  const options = [];
  const mp4First = (a, b) => (/avc|mp4/i.test(b.vcodec + b.mime) - /avc|mp4/i.test(a.vcodec + a.mime)) || (b.size - a.size);
  const audio = entry.audios.slice().sort((a, b) =>
    (/mp4a|m4a|mp4/i.test(b.acodec + b.mime) - /mp4a|m4a|mp4/i.test(a.acodec + a.mime)) || (b.bitrate - a.bitrate) || (b.size - a.size))[0];
  if (audio) {
    const heights = [...new Set(entry.videos.map((v) => v.height))].sort((a, b) => b - a);
    for (const h of heights.slice(0, 7)) {
      const v = entry.videos.filter((x) => x.height === h).sort(mp4First)[0];
      options.push({ label: (h ? h + "p" : "Best") + " MP4 (HD stream)", url: v.url, audioUrl: audio.url, size: fmtSize(v.size + audio.size), kind: "pair" });
    }
  }
  const plausible = (p) => p.size ? (!entry.duration || p.size / entry.duration >= 15000) : !options.length;
  for (const p of entry.progressive.filter(plausible).sort((a, b) => b.height - a.height)) {
    options.push({ label: (p.height ? p.height + "p" : "Video") + " MP4 (single file)", url: p.url, size: fmtSize(p.size), kind: "single" });
  }
  if (audio) options.push({ label: "Audio only", url: audio.url, size: fmtSize(audio.size), kind: "audio" });
  return { title: entry.title, duration: entry.duration, id: entry.id, options, t: entry.t };
}

const normTitle = (t) => String(t || "").toLowerCase().replace(/\.(mp4|mkv|webm|mov|avi|m4v|3gp|flv|wmv)$/i, "")
  .replace(/\s*-\s*google drive\s*$/i, "").replace(/[\s\u00a0]+/g, " ").trim();

function streamParam(url, name) {
  try { return new URL(url).searchParams.get(name) || ""; } catch (e) { return ""; }
}

// Drive preloads the videos next to the open one, so "the last stream list seen" is often the wrong video.
// Pick the open one by: its id in the address > the title shown in the page header > the stream being
// played right now. If none of these settle it, the menu asks which video.
async function driveFormats(tabId, docid, hints, requireTitle) {
  const store = await driveStore(tabId);
  const fresh = (e) => e && Date.now() - e.t < 4 * 3600 * 1000 && (e.progressive.length || e.videos.length);
  const entries = Object.values(store).filter(fresh).sort((a, b) => b.t - a.t);
  if (!entries.length) return null;
  let entry = null, how = "";
  if (docid && fresh(store[docid])) { entry = store[docid]; how = "address"; }
  // The address names a file whose streams haven't been seen: never offer a neighbour instead.
  if (docid && !entry) return { current: null, others: entries.map((e) => ({ id: e.id, title: e.title })), missing: docid };
  if (!entry && hints && hints.length) {
    const shown = hints.map(normTitle).filter((h) => h.length >= 3);
    const matches = entries.filter((e) => { const t = normTitle(e.title); return t && shown.some((h) => h === t); });
    const loose = matches.length ? matches : entries.filter((e) => { const t = normTitle(e.title); return t.length >= 4 && shown.some((h) => h.includes(t)); });
    if (loose.length === 1) { entry = loose[0]; how = "title"; }
  }
  if (!entry) {
    const playing = (await api.storage.session.get("playing:" + tabId))["playing:" + tabId];
    if (playing && Date.now() - playing.t < 10 * 60 * 1000) {
      entry = (playing.driveid && entries.find((e) => e.id === playing.driveid)) ||
        (playing.id && entries.find((e) => [...e.videos, ...e.audios, ...e.progressive].some((f) => streamParam(f.url, "id") === playing.id))) || null;
      if (entry) how = "playing";
    }
  }
  if (!entry && entries.length === 1) { entry = entries[0]; how = "only"; }
  // On a Drive page the open file's name is always on screen. A guess (stream playing / only one loaded)
  // whose name isn't shown is a preloaded neighbour: never offer it as "this video".
  if (entry && requireTitle && (how === "playing" || how === "only")) {
    const t = normTitle(entry.title);
    const shown = (hints || []).map(normTitle);
    if (!t || !shown.some((h) => h === t || (t.length >= 4 && h.includes(t)))) { entry = null; how = ""; }
  }
  const others = entries.filter((e) => e !== entry).map((e) => ({ id: e.id, title: e.title }));
  return { current: entry ? Object.assign(driveOptions(entry), { how }) : null, others };
}

async function driveFormatsFor(tabId, id) {
  const store = await driveStore(tabId);
  return store[id] ? driveOptions(store[id]) : null;
}

async function driveRequestInfo(tabId, docid) {
  const key = "drivereq:" + tabId;
  const all = (await api.storage.session.get(key))[key] || {};
  if (docid && all[docid]) return all[docid];
  return Object.values(all).sort((a, b) => b.t - a.t)[0] || null;
}

// ------------------------------------------------------------------ context menu

api.runtime.onInstalled.addListener(async () => {
  await api.contextMenus.removeAll();
  api.contextMenus.create({ id: "azdl-link", title: "Download with A-Z Downloader", contexts: ["link"] });
  api.contextMenus.create({ id: "azdl-media", title: "Download with A-Z Downloader", contexts: ["video", "audio", "image"] });
  api.contextMenus.create({ id: "azdl-page", title: "Download video from this page", contexts: ["page"] });
});

const VIDEO_PAGE = /\/(videos?|view_video|reels?|watch|shorts|share\/[vrp]|posts?|permalink|status|p|tv|clip|embed|story\.php|video\.php|watch\.php|view_video\.php)(\/|\?|$)|[?&](v|viewkey|video_id|vid|story_fbid|fbid)=/i;
const isVideoPage = (u) => {
  try { const parsed = new URL(u); return VIDEO_PAGE.test(parsed.pathname + parsed.search); }
  catch (e) { return false; }
};

api.contextMenus.onClicked.addListener(async (info, tab) => {
  const pageUrl = info.pageUrl || (tab && tab.url) || "";
  let ok;
  if (info.menuItemId === "azdl-page") {
    ok = await sendToApp(pageUrl, { media: true, title: tab && tab.title });
  } else {
    let url = info.menuItemId === "azdl-link" ? info.linkUrl : info.srcUrl;
    // Players using blob: URLs (YouTube etc.): hand over the page so the app can find the real stream.
    if (url && url.startsWith("blob:")) {
      const detected = tab ? await detectedFor(tab.id) : [];
      const stream = detected.find((d) => d.media) || detected[0];
      if (stream && stream.url) {
        ok = await sendToApp(stream.url, { referrer: pageUrl, media: true, title: tab && tab.title });
      } else {
        ok = await sendToApp(pageUrl, { media: true, title: tab && tab.title });
      }
    } else if (url && /^(https?|ftp):/i.test(url)) {
      const isMedia = info.menuItemId === "azdl-media" || isVideoPage(url) || (url === pageUrl && isVideoPage(pageUrl));
      ok = await sendToApp(url, { referrer: pageUrl, media: isMedia, title: tab && tab.title });
    } else return;
  }
  if (!ok) {
    api.action.setBadgeBackgroundColor({ color: "#cf222e" });
    api.action.setBadgeText({ text: "off" });
    setTimeout(() => api.action.setBadgeText({ text: "" }), 4000);
  }
});
