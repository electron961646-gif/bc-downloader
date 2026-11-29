// "Download this video" button shown over videos on web pages. Clicking it asks A-Z Downloader which
// qualities the video offers and lists them; picking one starts the download in the app right away.
(() => {
  if (window.__azdlVideoButton) return;
  window.__azdlVideoButton = true;

  const api = globalThis.browser || chrome;
  const MIN_WIDTH = 160, MIN_HEIGHT = 90;
  const log = (...a) => { try { console.info("[A-Z Downloader]", ...a); } catch (e) {} };

  // After the extension is reloaded or updated, this copy of the script keeps running in tabs that were
  // already open, but it can no longer reach the extension. Detect that instead of failing silently.
  const STALE = "A-Z Downloader's browser extension was updated or reloaded. Refresh this page (F5), then click Download again.";
  const extensionAlive = () => { try { return !!(api.runtime && api.runtime.id); } catch (e) { return false; } };
  async function send(msg) {
    if (!extensionAlive()) throw new Error(STALE);
    try { return await api.runtime.sendMessage(msg); }
    catch (e) {
      if (/context invalidated|receiving end does not exist|Extension context/i.test(String(e && e.message))) throw new Error(STALE);
      throw e;
    }
  }
  let enabled = true;
  api.storage.local.get({ showButton: true }).then((c) => { enabled = c.showButton; });
  api.storage.onChanged.addListener((changes) => {
    if (changes.showButton) enabled = changes.showButton.newValue;
  });

  // ------------------------------------------------------------------ UI (isolated from the page's CSS)

  const host = document.createElement("azdl-video-button");
  host.style.cssText = "all:initial;position:fixed;z-index:2147483647;top:0;left:0;display:none;";
  const root = host.attachShadow({ mode: "open" });
  root.innerHTML = `
    <style>
      :host { all: initial; }
      * { box-sizing: border-box; font-family: "Segoe UI", system-ui, sans-serif; }
      .wrap { display: flex; flex-direction: column; align-items: flex-end; gap: 6px; }
      .bar { display: flex; align-items: stretch; border-radius: 8px; overflow: hidden;
             box-shadow: 0 4px 14px rgba(0,0,0,.35); background: #0b5cd5; }
      button { all: unset; cursor: pointer; color: #fff; font-size: 13px; line-height: 1; }
      .main { display: flex; align-items: center; gap: 8px; padding: 8px 12px 8px 10px; font-weight: 600;
              background: linear-gradient(180deg, #2f80ff, #0b5cd5); }
      .main:hover { background: linear-gradient(180deg, #4b93ff, #1667e3); }
      .close { padding: 8px 9px; border-left: 1px solid rgba(255,255,255,.25); font-size: 15px; opacity: .85; }
      .close:hover { opacity: 1; background: rgba(0,0,0,.15); }
      button:focus-visible { outline: 2px solid #fff; outline-offset: -3px; }
      .menu { width: 300px; max-height: 330px; overflow-x: hidden; overflow-y: auto; background: #1d2330; color: #e8ecf3;
              scrollbar-width: thin; scrollbar-color: #4b5675 #1d2330;
              border: 1px solid #39425a; border-radius: 8px; box-shadow: 0 10px 28px rgba(0,0,0,.45); }
      .head { padding: 10px 12px 8px; border-bottom: 1px solid #323a50; }
      .title { font-size: 13px; font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
      .sub { font-size: 11.5px; color: #9aa5bb; margin-top: 3px; }
      .note { padding: 6px 12px 10px; line-height: 1.35; }
      .item, .foot { box-sizing: border-box; }
      .item { display: flex; justify-content: space-between; gap: 10px; width: 100%; padding: 9px 12px;
              font-size: 13px; color: #e8ecf3; }
      .item:hover, .item:focus-visible { background: #2a3550; outline: none; }
      .item .size { color: #9aa5bb; font-variant-numeric: tabular-nums; white-space: nowrap; }
      .group { padding: 8px 12px 4px; font-size: 11px; letter-spacing: .05em; text-transform: uppercase; color: #7f8aa3; }
      .msg { padding: 14px 12px; font-size: 13px; line-height: 1.4; }
      .msg.ok { color: #7ee2a8; } .msg.bad { color: #ffb4a8; }
      .spin { display: inline-block; width: 12px; height: 12px; margin-right: 8px; vertical-align: -2px;
              border: 2px solid #5b6886; border-top-color: #9cc3ff; border-radius: 50%; animation: s .8s linear infinite; }
      @keyframes s { to { transform: rotate(360deg); } }
      .foot { display: block; width: 100%; padding: 9px 12px; font-size: 12px; color: #9cc3ff; border-top: 1px solid #323a50; }
      .foot:hover { background: #2a3550; }
    </style>
    <div class="wrap">
      <div class="bar">
        <button class="main" title="Download this video with A-Z Downloader">
          <svg width="16" height="16" viewBox="0 0 16 16" aria-hidden="true"><rect width="16" height="16" rx="3.5" fill="#fff" fill-opacity=".18"/>
            <path d="M7 3h2v5h2.6L8 11.6 4.4 8H7z M4 12.6h8v1.3H4z" fill="#fff"/></svg>
          <span>Download this video</span>
        </button>
        <button class="close" title="Hide for this video" aria-label="Hide">×</button>
      </div>
      <div class="menu" hidden></div>
    </div>`;
  const mainButton = root.querySelector(".main");
  const closeButton = root.querySelector(".close");
  const menu = root.querySelector(".menu");

  // Keep the page (e.g. YouTube's play/pause on click) from reacting to clicks on the button.
  ["click", "mousedown", "mouseup", "pointerdown", "pointerup", "dblclick", "keydown"].forEach((t) =>
    host.addEventListener(t, (e) => e.stopPropagation()));

  // ------------------------------------------------------------------ which video, and where

  let target = null;          // the video the button belongs to
  let pointer = { x: -1, y: -1 };
  let lastUrl = location.href;
  let busy = false;           // a lookup started by a click is running
  let dismissed = new WeakSet();
  const cache = new Map();     // page URL -> formats answer
  const inflight = new Map();  // page URL -> Promise, so prefetch and a click don't both run yt-dlp
  const prefetched = new WeakSet();   // videos we've already started finding qualities for
  let prefetchTimer = 0;

  // Ask the app for a page's qualities once, sharing one request between prefetch and the menu click.
  function fetchFormats(pageUrl) {
    if (cache.has(pageUrl)) return Promise.resolve(cache.get(pageUrl));
    if (inflight.has(pageUrl)) return inflight.get(pageUrl);
    const p = send({ type: "formats", url: pageUrl, referrer: location.href })
      .then((answer) => {
        inflight.delete(pageUrl);
        if (answer && answer.options && answer.options.length) cache.set(pageUrl, answer);
        return answer;
      })
      .catch((e) => { inflight.delete(pageUrl); throw e; });
    inflight.set(pageUrl, p);
    return p;
  }

  // While the viewer watches, quietly find the qualities so the menu is instant when they click.
  async function prefetch(video) {
    if (prefetched.has(video)) return;
    prefetched.add(video);
    try {
      const pageUrl = await videoAddress(video);
      if (isVideoPage(pageUrl) || Media_isLikelyPage()) await fetchFormats(pageUrl);
    } catch (e) { /* ignore; the click will try again */ }
  }

  // Only auto-prefetch where the page itself is a video page (YouTube watch, Vimeo...), not every embed.
  function Media_isLikelyPage() {
    return isVideoPage(location.href);
  }

  document.addEventListener("mousemove", (e) => { pointer = { x: e.clientX, y: e.clientY }; }, { passive: true, capture: true });

  // Players often move the <video> element itself (YouTube shifts it far above the player when paused)
  // inside a player box of the same size. Use that box: it is where the viewer sees the video.
  const playerRect = (v) => {
    if (v.tagName === "IFRAME") return v.getBoundingClientRect();
    const r = v.getBoundingClientRect();
    const known = v.closest(".html5-video-player");   // YouTube, including embeds
    if (known) return known.getBoundingClientRect();
    let p = v.parentElement;
    for (let depth = 0; p && depth < 6; depth++, p = p.parentElement) {
      const pr = p.getBoundingClientRect();
      const similar = Math.abs(pr.width - r.width) <= r.width * 0.3 && Math.abs(pr.height - r.height) <= r.height * 0.3;
      if (similar && pr.width >= MIN_WIDTH && pr.height >= MIN_HEIGHT) return pr;
    }
    return r;
  };

  const visibleRect = (v) => {
    const r = playerRect(v);
    const maxDim = Math.max(r.width, r.height);
    const minDim = Math.min(r.width, r.height);
    if (maxDim < MIN_WIDTH || minDim < MIN_HEIGHT) return null;
    if (r.bottom < 20 || r.top > innerHeight - 20 || r.right < 20 || r.left > innerWidth - 20) return null;
    return r;
  };
  const inside = (r, p) => p.x >= r.left && p.x <= r.right && p.y >= r.top && p.y <= r.bottom;
  const overHost = () => host.style.display !== "none" && inside(host.getBoundingClientRect(), pointer);
  const playing = (v) => v.tagName === "IFRAME" || (!v.paused && !v.ended && (v.readyState > 1 || v.currentTime > 0));

  // Stream lists caught by drive-hook.js (page world) are passed on to the background script.
  window.addEventListener("message", (e) => {
    try {
      if (e.source !== window || !e.data || e.data.__azdlHook !== 1) return;
      send({ type: "drivePlayback", url: e.data.url, text: e.data.text, page: location.href }).catch(() => {});
    } catch (err) {}
  });

  let mediaDetectedOnPage = false;
  api.runtime.onMessage.addListener((msg, sender, sendResponse) => {
    if (msg && msg.type === "headerTitles") {
      if (window.top === window) sendResponse(headerTitles());
      return;
    }
    if (msg && msg.type === "driveLookup") {
      if (window.top !== window) return;
      driveLookup(msg.docid || "").then(sendResponse, () => sendResponse(null));
      return true;
    }
    if (msg && msg.type === "mediaDetected") {
      mediaDetectedOnPage = true;
      place();
    }
  });

  const isVideoIframe = (el) => {
    try {
      if (el.tagName !== "IFRAME") return false;
      const src = (el.src || el.dataset.src || "").toLowerCase();
      if (/(embed|\/e\/|player|video|vplayer|luluvido|lulustream|streamtape|dood|filemoon|streamwish|vidhide|mp4|m3u8)/i.test(src)) return true;
      const cls = (el.className || "") + " " + (el.parentElement ? el.parentElement.className : "");
      if (/(video|player|responsive-player)/i.test(cls)) return true;
      if (mediaDetectedOnPage && el.offsetWidth >= 200 && el.offsetHeight >= 120) return true;
    } catch (e) {}
    return false;
  };

  // Sites built from web components (MSN, some news and shop sites) keep their <video> inside shadow DOM,
  // where document.querySelectorAll can't see it. Open shadow roots that contain a video are found by a full
  // scan every few seconds (a scan walks the whole page, so not on every tick) and then queried directly.
  let shadowRoots = [], lastShadowScan = 0;
  function scanShadowRoots() {
    const found = [];
    const walk = (root, depth) => {
      if (depth > 12) return;
      for (const el of root.querySelectorAll("*")) {
        const sr = el.shadowRoot;
        if (sr && sr !== root) {
          if (sr.querySelector("video")) found.push(sr);
          walk(sr, depth + 1);
        }
      }
    };
    try { walk(document, 0); } catch (e) { log("shadow scan failed", e); }
    shadowRoots = found;
    lastShadowScan = Date.now();
  }
  function allVideos() {
    if (Date.now() - lastShadowScan > (shadowRoots.length ? 2000 : 4000)) scanShadowRoots();
    const list = [...document.querySelectorAll("video")];
    for (const sr of shadowRoots) if (sr.host && sr.host.isConnected) list.push(...sr.querySelectorAll("video"));
    return list;
  }

  // Walks up from an element to the document, crossing shadow-DOM boundaries.
  function ancestors(el, max = 40) {
    const out = [];
    for (let n = el; n && out.length < max; ) {
      n = n.parentNode;
      if (n && n.nodeType === 11) n = n.host;   // shadow root -> its host element
      if (!n || n === document) break;
      out.push(n);
    }
    return out;
  }

  // Like IDM, show the button on any video or player iframe on screen, paused or playing.
  // When there are several, prefer the one under the mouse, then playing, then biggest.
  function pickVideo() {
    let best = null, bestScore = 0;
    for (const v of allVideos()) {
      if (dismissed.has(v)) continue;
      const r = visibleRect(v);
      if (!r) continue;
      const hovered = inside(r, pointer) || (v === target && overHost());
      const score = r.width * r.height * (hovered ? 100 : playing(v) ? 10 : 1);
      if (score > bestScore) { best = v; bestScore = score; }
    }
    if (best) return best;

    // Check embedded player iframes (like IDM does)
    for (const iframe of document.querySelectorAll("iframe")) {
      if (dismissed.has(iframe)) continue;
      if (!isVideoIframe(iframe)) continue;
      const r = visibleRect(iframe);
      if (!r) continue;
      const hovered = inside(r, pointer) || (iframe === target && overHost());
      const score = r.width * r.height * (hovered ? 50 : 2);
      if (score > bestScore) { best = iframe; bestScore = score; }
    }
    return best;
  }

  function place() {
    // In fullscreen only the fullscreen element is drawn, so the button has to live inside it.
    const fs = document.fullscreenElement;
    const parent = fs && fs.tagName !== "VIDEO" ? fs : document.documentElement;
    if (host.parentNode !== parent) parent.appendChild(host);

    if (location.href !== lastUrl) {
      lastUrl = location.href;
      dismissed = new WeakSet();
      // Facebook and other single-page sites change the address as a video opens; don't drop a lookup
      // the viewer just started.
      if (!busy) closeMenu();
    }
    const v = menu.hidden ? (enabled ? pickVideo() : null) : target;
    if (!v) { host.style.display = "none"; target = null; return; }
    if (v !== target) { target = v; closeMenu(); }
    // On a video page (YouTube watch, etc.) start finding qualities while it plays, so the click is instant.
    if (enabled && playing(v) && Media_isLikelyPage()) prefetch(v);
    const r = playerRect(v);
    host.style.display = "block";
    const w = host.getBoundingClientRect().width || 220;
    host.style.left = Math.max(8, Math.min(innerWidth - w - 8, r.right - w - 12)) + "px";
    host.style.top = Math.max(8, r.top + 12) + "px";
  }
  // Follow the player smoothly while a video is on screen; otherwise check rarely, and not at all in
  // background tabs, so frames without video cost next to nothing.
  function tick() {
    if (!document.hidden) {
      try { place(); } catch (e) { log("place failed", e); }   // never let one error stop the loop
    }
    const busy = target || document.getElementsByTagName("video").length > 0 || shadowRoots.length > 0;
    setTimeout(tick, document.hidden ? 2000 : busy ? 250 : 1500);
  }
  // Started at the end of this script (see the bottom): place() uses helpers defined further down, and
  // calling it now, while a video is already playing, would throw and stop the loop for good.
  document.addEventListener("fullscreenchange", place);
  document.addEventListener("visibilitychange", () => { if (!document.hidden) place(); });

  // ------------------------------------------------------------------ menu

  function closeMenu() { menu.hidden = true; menu.replaceChildren(); }

  function el(tag, cls, text) {
    const e = document.createElement(tag);
    if (cls) e.className = cls;
    if (text != null) e.textContent = text;
    return e;
  }

  // A spinner always shows how long it has been waiting, and what usually helps when it takes long.
  let spinTimer = 0;
  function message(text, kind, spinner) {
    clearInterval(spinTimer);
    menu.replaceChildren();
    const m = el("div", "msg " + (kind || ""));
    if (spinner) m.appendChild(el("span", "spin"));
    const t = document.createTextNode(text);
    m.appendChild(t);
    menu.appendChild(m);
    if (spinner) {
      const start = Date.now();
      spinTimer = setInterval(() => {
        if (!m.isConnected) { clearInterval(spinTimer); return; }
        const s = Math.round((Date.now() - start) / 1000);
        t.textContent = text + "  " + s + "s" + (s >= 25 ? " — the first time on a site can take up to a minute" : "");
      }, 1000);
    }
  }

  function formatSize(bytes) {
    if (!bytes) return "";
    const u = ["B", "KB", "MB", "GB"];
    let i = 0;
    while (bytes >= 1024 && i < u.length - 1) { bytes /= 1024; i++; }
    return "~" + bytes.toFixed(bytes >= 100 || i === 0 ? 0 : 1) + " " + u[i];
  }

  function formatTime(s) {
    if (!s) return "";
    s = Math.round(s);
    const h = Math.floor(s / 3600), m = Math.floor((s % 3600) / 60), sec = s % 60;
    return (h ? h + ":" + String(m).padStart(2, "0") : m) + ":" + String(sec).padStart(2, "0");
  }

  async function download(pageUrl, title, choice, button, referrer) {
    button.disabled = true;
    const ok = await send({ type: "download", url: pageUrl, title, choice, referrer: referrer || location.href });
    message(ok ? "Downloading in A-Z Downloader: " + (choice ? choice.label : "video file") : "Couldn't reach A-Z Downloader. Is it running?",
      ok ? "ok" : "bad");
    if (ok) setTimeout(closeMenu, 2200);
  }

  function render(pageUrl, answer) {
    menu.replaceChildren();
    const head = el("div", "head");
    head.appendChild(el("div", "title", answer.title || document.title));
    const meta = [answer.site, formatTime(answer.duration)].filter(Boolean).join(" · ");
    if (meta) head.appendChild(el("div", "sub", meta));
    menu.appendChild(head);

    const targetUrl = answer.streamUrl || pageUrl;

    const video = answer.options.filter((o) => !o.audioFormat);
    const audio = answer.options.filter((o) => o.audioFormat);
    const add = (o) => {
      const b = el("button", "item");
      b.appendChild(el("span", "", o.label));
      b.appendChild(el("span", "size", formatSize(o.size)));
      b.addEventListener("click", () => download(targetUrl, answer.title, o, b, answer.referrer));
      menu.appendChild(b);
    };
    if (video.length) { menu.appendChild(el("div", "group", "Video")); video.forEach(add); }
    if (audio.length) { menu.appendChild(el("div", "group", "Audio only")); audio.forEach(add); }

    if (answer.options && answer.options.length) {
      const more = el("button", "foot", "More options in A-Z Downloader…");
      more.addEventListener("click", async () => {
        await send({ type: "download", url: targetUrl, title: answer.title, referrer: answer.referrer || location.href });
        closeMenu();
      });
      menu.appendChild(more);
    }
  }

  // ------------------------------------------------------------------ which address to analyze

  // Addresses that are a single video or post, as opposed to a feed or home page.
  const VIDEO_PAGE = /\/(videos?|view_video|reels?|watch|shorts|share\/[vrp]|posts?|permalink|status|p|tv|clip|embed|story\.php|video\.php|watch\.php|view_video\.php)(\/|\?|$)|[?&](v|viewkey|video_id|vid|story_fbid|fbid)=|\/groups\/[^\/]+\/(posts|permalink)\//i;

  const isFeedOrRoot = (url) => {
    try {
      const u = new URL(url);
      if (u.pathname === "/" || u.pathname === "" || u.pathname === "/feed" || u.pathname === "/feed/") return true;
      if (u.pathname === "/watch" || u.pathname === "/watch/") return !u.searchParams.has("v");
      if (u.pathname === "/reels" || u.pathname === "/reels/") return true;
      if (!u.search || /checkpoint|ref=|sk=|feed/i.test(u.search)) {
        if (u.pathname === "/" || u.pathname === "") return true;
      }
      return false;
    } catch (e) { return false; }
  };

  const isEmbedIframe = () => {
    if (window.top === window) return false;
    try {
      const host = location.hostname.toLowerCase();
      if (/youtube\.com|youtu\.be|dailymotion\.com|vimeo\.com|twitch\.tv|facebook\.com/i.test(host)) return false;
    } catch (e) {}
    return true;
  };

  const isVideoPage = (url) => {
    try {
      if (isEmbedIframe()) return false;
      const u = new URL(url);
      return VIDEO_PAGE.test(u.pathname + u.search) && !isFeedOrRoot(url);
    } catch (e) { return false; }
  };

  // ------------------------------------------------------------------ Facebook / Instagram / Threads

  // Meta's players stream separate video and audio files from their CDN; the background script decodes
  // which post and which track each file is. That gives the exact post of the video that is playing
  // (better than guessing from links in a feed), and, when the post page can't be read, the two files
  // themselves to download and join.
  const isMetaPage = () => /(^|\.)(facebook\.com|instagram\.com|threads\.net|threads\.com)$/i.test(location.hostname);

  // Instagram post codes are the media id written in base64 with this alphabet.
  function igShortcode(mediaId) {
    try {
      const abc = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
      let n = BigInt(mediaId.split("_")[0]), code = "";
      while (n > 0n) { code = abc[Number(n % 64n)] + code; n /= 64n; }
      return code;
    } catch (e) { return ""; }
  }

  async function metaTracks() {
    const detected = (await send({ type: "detectedHere" })) || [];
    return detected.filter((d) => d.meta).sort((a, b) => (b.t || 0) - (a.t || 0));
  }

  // The post address for the most recently streamed Meta video on this page.
  async function metaPostUrl() {
    for (const d of await metaTracks()) {
      if (d.meta.videoId && /facebook\.com$/i.test(location.hostname)) return "https://www.facebook.com/watch/?v=" + d.meta.videoId;
      if (d.meta.igMediaId) {
        const code = igShortcode(d.meta.igMediaId);
        if (code) return "https://www.instagram.com/p/" + code + "/";
      }
    }
    return null;
  }

  // The best video track and the audio track of the asset that played most recently.
  async function metaPair() {
    const tracks = await metaTracks();
    const audio = tracks.find((d) => d.meta.track === "audio");
    const sameAsset = (d) => !audio || !audio.meta.asset || !d.meta.asset || d.meta.asset === audio.meta.asset;
    const videos = tracks.filter((d) => d.meta.track === "video" && sameAsset(d))
      .sort((a, b) => (b.meta.quality - a.meta.quality) || (b.meta.bitrate - a.meta.bitrate) || (b.size - a.size));
    const both = tracks.find((d) => d.meta.track === "both" && sameAsset(d));
    if (videos.length && audio) return { video: videos[0], audio };
    if (both) return { video: both, audio: null };
    return null;
  }

  // On feeds (Facebook, Instagram, X, LinkedIn...) the address bar is the feed, not the video: use the
  // link of the post the video sits in. Facebook only fills in some post links when they are pointed
  // at, so nudge those first.
  // MSN articles embed each video in <video-card id="AA…"> (inside shadow DOM); its own page is
  // msn.com/<locale>/news/video/x/vi-<id>, which yt-dlp's MSN extractor reads. Articles can hold several
  // videos, so this names the one whose button was clicked.
  function msnVideoUrl(v) {
    if (!v || !/(^|\.)msn\.com$/i.test(location.hostname)) return null;
    const card = ancestors(v).find((a) => a.tagName === "VIDEO-CARD" && /^AA[0-9A-Za-z]{4,10}$/.test(a.id || ""));
    if (!card) return null;
    const locale = (location.pathname.split("/")[1] || "").toLowerCase();
    return "https://www.msn.com/" + (/^[a-z]{2}-[a-z]{2}$/.test(locale) ? locale : "en-us") + "/news/video/x/vi-" + card.id;
  }

  async function videoAddress(v) {
    const msn = msnVideoUrl(v);
    if (msn) return msn;
    if (isVideoPage(location.href)) return location.href;
    if (isMetaPage() && v && v.tagName === "VIDEO" && playing(v)) {
      const fromPlayer = await metaPostUrl();
      if (fromPlayer) return fromPlayer;
    }
    const posts = [];
    for (let p = v.parentElement; p && p !== document.body && p !== document.documentElement; p = p.parentElement) {
      posts.push(p);
      if (posts.length >= 60) break;
    }
    const find = () => {
      for (const container of posts) {
        for (const a of container.querySelectorAll("a[href]")) {
          const href = a.href;
          if (/^https?:/i.test(href) && isVideoPage(href)) return href;
        }
        const vid = container.getAttribute("data-video-id") || (container.dataset && container.dataset.videoId);
        if (vid && /^\d+$/.test(vid)) return "https://www.facebook.com/watch/?v=" + vid;
      }
      return null;
    };
    let found = find();
    if (!found) {
      const post = posts.find((p) => p.getAttribute("role") === "article" || (p.dataset && p.dataset.pagelet && p.dataset.pagelet.includes("FeedUnit"))) || posts[Math.min(posts.length - 1, 20)];
      if (post) {
        for (const a of post.querySelectorAll('a[href="#"], a[role="link"]')) {
          ["mouseover", "mouseenter"].forEach((t) => {
            try { a.dispatchEvent(new MouseEvent(t, { bubbles: true, cancelable: true, view: window })); }
            catch (e) { a.dispatchEvent(new Event(t, { bubbles: true })); }
          });
        }
        await new Promise((r) => setTimeout(r, 400));
        found = find();
      }
    }
    if (found) return found;
    return isFeedOrRoot(location.href) ? null : location.href;
  }

  function bestReferrer(sPage, iframeSrc) {
    if (iframeSrc && /^https?:/i.test(iframeSrc)) return iframeSrc;
    if (sPage && /^https?:/i.test(sPage)) {
      try {
        const u = new URL(sPage);
        if (u.pathname && u.pathname !== "/" && u.pathname !== "") return sPage;
      } catch (e) { }
    }
    return location.href;
  }

  // A plain video file (not a stream or blob) can also be fetched directly.
  function directFile(v) {
    let src = v.currentSrc || v.src || "";
    if (!src && v.querySelector("source")) src = v.querySelector("source").src || "";
    return /^https?:/i.test(src) && !/\.(m3u8|mpd)(\?|$)/i.test(src) ? src : null;
  }

  // Every click ends in a menu or a message: lookups that fail, or a stale copy of this script, say so.
  async function openMenu() {
    if (!menu.hidden) { closeMenu(); return; }
    menu.hidden = false;
    message("Finding available qualities…", "", true);
    if (!extensionAlive()) { message(STALE, "bad"); return; }
    busy = true;
    log("Download clicked", { page: location.href, video: target && target.tagName });
    try { await findQualities(); }
    catch (e) {
      log("lookup failed", e);
      if (!menu.hidden) message((e && e.message) || "Something went wrong finding this video. Try again.", "bad");
    }
    finally { busy = false; }
  }

  // ------------------------------------------------------------------ Google Drive

  const isGoogleVideoHost = () => /(^|\.)(drive|docs)\.google\.com$|^youtube\.googleapis\.com$|(^|\.)googleusercontent\.com$/i.test(location.hostname);

  function driveDocId() {
    const pick = (u) => { const m = String(u || "").match(/(?:\/file\/d\/|[?&](?:docid|id)=)([\w-]{20,})/); return m ? m[1] : ""; };
    return pick(location.href) || (target && target.tagName === "IFRAME" ? pick(target.src) : "") ||
      pick((document.querySelector('iframe[src*="docid="], iframe[src*="/file/d/"]') || {}).src);
  }

  async function sha1Hex(text) {
    const buf = await crypto.subtle.digest("SHA-1", new TextEncoder().encode(text));
    return [...new Uint8Array(buf)].map((b) => b.toString(16).padStart(2, "0")).join("");
  }

  function cookieValue(name) {
    const m = document.cookie.match(new RegExp("(?:^|;\\s*)" + name.replace(/[-[\]{}()*+?.,\\^$|#]/g, "\\$&") + "=([^;]*)"));
    return m ? decodeURIComponent(m[1]) : "";
  }

  // Google's web sign-in header for API calls, built the same way Google's own pages build it.
  async function sapisidHash(origin) {
    const ts = Math.floor(Date.now() / 1000);
    const parts = [];
    for (const [scheme, cookie] of [["SAPISIDHASH", "SAPISID"], ["SAPISID1PHASH", "__Secure-1PAPISID"], ["SAPISID3PHASH", "__Secure-3PAPISID"]]) {
      const v = cookieValue(cookie) || (scheme === "SAPISIDHASH" ? cookieValue("__Secure-3PAPISID") : "");
      if (v) parts.push(scheme + " " + ts + "_" + await sha1Hex(ts + " " + v + " " + origin));
    }
    return parts.join(" ");
  }

  // When the player's stream list wasn't caught (page opened before the extension loaded, or the player
  // asked from a worker), ask Drive for it again from this page, signed in as the viewer.
  async function askDriveAgain(docid) {
    if (!/(^|\.)(drive|docs)\.google\.com$/i.test(location.hostname)) return false;
    const info = await send({ type: "driveRequest", docid }).catch(() => null);
    const id = docid || (info && (info.url.match(/media\/([\w-]{20,})/) || [])[1]);
    if (!id) return false;
    const url = (info && info.url) || ("https://content-workspacevideo-pa.googleapis.com/v1/drive/media/" + id + "/playback?key=AIzaSyDVQw45DwoYh632gvsP5vPDqEKvb-Ywnb8");
    const authUser = (location.pathname.match(/\/u\/(\d+)\//) || [])[1] || "0";
    const attempts = [];
    if (info && info.headers && Object.keys(info.headers).length) attempts.push(Object.assign({}, info.headers));
    const fresh = Object.assign({}, (info && info.headers) || {}, { "X-Goog-AuthUser": authUser });
    const auth = await sapisidHash(location.origin).catch(() => "");
    if (auth) fresh.Authorization = auth;
    attempts.push(fresh);
    attempts.push({});
    for (const headers of attempts) {
      try {
        const r = await fetch(url, { credentials: "include", headers });
        if (!r.ok) { log("Drive playback answered", r.status); continue; }
        const text = await r.text();
        const ok = await send({ type: "drivePlayback", url, text, page: location.href });
        if (ok) return true;
      } catch (e) { log("Drive playback request failed", e); }
    }
    return false;
  }

  // Titles the page shows near its top (Drive's header shows the open file's name). Used to tell the open
  // video apart from the ones Drive preloads next to it.
  function headerTitles() {
    const out = new Set();
    const add = (t) => { t = String(t || "").replace(/\s+/g, " ").trim(); if (t.length >= 3 && t.length <= 200) out.add(t); };
    add(document.title);
    try {
      const doc = window.top === window ? document : null;
      if (doc) {
        for (const e of doc.querySelectorAll("[data-tooltip], [aria-label], h1, h2, span, div")) {
          if (out.size > 80) break;
          if (e.children.length > 2) continue;
          const r = e.getBoundingClientRect();
          if (r.top < 0 || r.top > 130 || r.width < 30 || r.height < 8 || r.height > 60) continue;
          const st = getComputedStyle(e);
          if (st.visibility === "hidden" || st.display === "none" || Number(st.opacity) === 0) continue;
          add(e.textContent);
          add(e.getAttribute("data-tooltip"));
        }
      }
    } catch (err) {}
    return [...out];
  }

  function renderDriveChooser(answer) {
    menu.replaceChildren();
    const head = el("div", "head");
    head.appendChild(el("div", "title", "Which video?"));
    head.appendChild(el("div", "sub", answer.docid || answer.shownTitle
      ? "The open video's streams weren't caught yet (press play for a few seconds, or refresh with F5). Videos Drive did load:"
      : "Drive loaded several videos on this page. Pick the one to download."));
    menu.appendChild(head);
    for (const o of answer.others) {
      const b = el("button", "item");
      b.appendChild(el("span", "", o.title || o.id));
      b.addEventListener("click", async () => {
        const d = await send({ type: "driveFormatsFor", id: o.id }).catch(() => null);
        if (d && d.options && d.options.length) renderDrive(d, answer.others.filter((x) => x.id !== o.id)); else message("This video's streams have expired. Refresh the page (F5) and play it again.", "bad");
      });
      menu.appendChild(b);
    }
  }

  function renderDrive(d, others) {
    menu.replaceChildren();
    const head = el("div", "head");
    const title = d.title || document.title.replace(/\s*-\s*Google Drive\s*$/i, "");
    head.appendChild(el("div", "title", title));
    const how = { address: "matched by file id", title: "matched by the name on screen", playing: "the stream now playing", only: "only video loaded" }[d.how] || "";
    let ver = "";
    try { ver = "ext " + api.runtime.getManifest().version; } catch (e) {}
    head.appendChild(el("div", "sub", ["Google Drive", formatTime(d.duration), how, ver].filter(Boolean).join(" · ")));
    menu.appendChild(head);
    const groups = [["pair", "Video (HD)"], ["single", "Video (single file)"], ["audio", "Audio only"]];
    for (const [kind, name] of groups) {
      const list = d.options.filter((o) => o.kind === kind);
      if (!list.length) continue;
      menu.appendChild(el("div", "group", name));
      for (const o of list) {
        const b = el("button", "item");
        b.appendChild(el("span", "", o.label));
        b.appendChild(el("span", "size", formatSize(o.size)));
        b.addEventListener("click", async () => {
          b.disabled = true;
          const ok = await send({ type: "driveDownload", option: o, title });
          message(ok ? "Downloading in A-Z Downloader: " + o.label : "Couldn't reach A-Z Downloader. Is it running?", ok ? "ok" : "bad");
          if (ok) setTimeout(closeMenu, 2200);
        });
        menu.appendChild(b);
      }
    }
    if (others && others.length) {
      menu.appendChild(el("div", "group", "Not this video? Other videos on this page"));
      for (const o of others.slice(0, 8)) {
        const b = el("button", "item");
        b.appendChild(el("span", "", o.title || o.id));
        b.addEventListener("click", async () => {
          const d2 = await send({ type: "driveFormatsFor", id: o.id }).catch(() => null);
          if (d2 && d2.options && d2.options.length) renderDrive(d2, others.filter((x) => x.id !== o.id).concat([{ id: d.id, title: d.title }]));
        });
        menu.appendChild(b);
      }
    }
  }

  const normName = (t) => String(t || "").toLowerCase().replace(/\.(mp4|mkv|webm|mov|avi|m4v|3gp|flv|wmv)\b/g, "")
    .replace(/[\s\u00a0]+/g, " ").trim();
  const escRe = (t) => t.replace(/[-[\]{}()*+?.,\\^$|#]/g, "\\$&");

  // Drive's file list keeps each file's id on its row (data-id). The open file's name is in the header, so
  // the row with that exact name gives the open file's id: the strongest proof of which video is on screen.
  function docIdFromTitles(titles) {
    const skip = /^(file|view|tools|help|share|chapters|transcript|get answers from drive|google drive|home|my drive)$/;
    const names = [...new Set(titles.map(normName))].filter((t) => t.length >= 4 && !skip.test(t));
    if (!names.length) return "";
    const found = new Set();
    for (const el of document.querySelectorAll("[data-id]")) {
      const id = el.getAttribute("data-id") || "";
      if (!/^[\w-]{25,}$/.test(id)) continue;
      const label = normName((el.getAttribute("aria-label") || "") + " " + (el.getAttribute("data-tooltip") || "") + " " + (el.textContent || "").slice(0, 400));
      for (const n of names) {
        if (new RegExp("(^|\\s)" + escRe(n) + "($|[\\s.])").test(label)) found.add(id + "|" + n);
      }
    }
    // Prefer the longest (most specific) name that points at exactly one file.
    const byName = new Map();
    for (const f of found) { const [id, n] = f.split("|"); if (!byName.has(n)) byName.set(n, new Set()); byName.get(n).add(id); }
    const best = [...byName.entries()].filter(([, ids]) => ids.size === 1).sort((a, b) => b[0].length - a[0].length)[0];
    return best ? [...best[1]][0] : "";
  }

  // Runs in the top Drive page (it sees the header, the file list and Drive's own sign-in).
  async function driveLookup(docidHint) {
    const titles = headerTitles();
    const docid = docidHint || driveDocId() || docIdFromTitles(titles);
    log("Drive lookup: id", docid || "(unknown)", "titles", titles.slice(0, 6));
    const requireTitle = /(^|\.)(drive|docs)\.google\.com$/i.test(location.hostname);
    let a = await send({ type: "driveFormats", docid, hints: titles, requireTitle }).catch(() => null);
    if (!(a && a.current) && (docid || !(a && a.others && a.others.length))) {
      if (await askDriveAgain(docid)) a = await send({ type: "driveFormats", docid, hints: titles, requireTitle }).catch(() => null);
    }
    a = a || { current: null, others: [] };
    a.docid = docid;
    a.shownTitle = titles.find((t) => normName(t).length >= 4 && !/^(google drive|file|view|tools|help|share|chapters|transcript|get answers from drive)$/.test(normName(t))) || "";
    return a;
  }

  async function tryDrive() {
    let onDrive = isGoogleVideoHost();
    if (!onDrive) {
      const tabUrl = await send({ type: "tabUrl" }).catch(() => "");
      onDrive = /^https:\/\/(drive|docs)\.google\.com\//i.test(tabUrl || "");
    }
    if (!onDrive) return false;
    message("Reading the Google Drive video…", "", true);
    const a = window.top === window
      ? await driveLookup(driveDocId())
      : await send({ type: "driveViaTop", docid: driveDocId() }).catch(() => null);
    if (menu.hidden) return true;
    log("Drive pick:", a && a.current ? a.current.title + " (by " + a.current.how + ")" : "none", a && a.others ? a.others.length + " other(s)" : "");
    if (a && a.current && a.current.options.length) { renderDrive(a.current, a.others); return true; }
    // The open file is known (by id) but the player's streams weren't caught: let the app fetch that exact
    // file through Drive with your sign-in, instead of offering a different video.
    if (a && a.docid) {
      message("Asking A-Z Downloader for this Drive file…", "", true);
      const fileUrl = "https://drive.google.com/file/d/" + a.docid + "/view";
      const viaApp = await fetchFormats(fileUrl).catch(() => null);
      if (menu.hidden) return true;
      if (viaApp && viaApp.options && viaApp.options.length) {
        render(fileUrl, Object.assign({}, viaApp, { streamUrl: fileUrl, site: "Google Drive · by file id" }));
        return true;
      }
      if (viaApp && viaApp.notRunning) { message("A-Z Downloader isn't running. Start it, then try again.", "bad"); return true; }
      if (viaApp && viaApp.error && /Allow this browser|Still reading/i.test(viaApp.error)) { message(viaApp.error, "bad"); return true; }
    }
    if (a && a.others && a.others.length) { renderDriveChooser(a); return true; }
    message("Asking A-Z Downloader about this Drive file…", "", true);
    return false;
  }

  async function findQualities() {
    if (await tryDrive()) return;

    const isTopVideoPage = isVideoPage(location.href);
    const isIframe = !isTopVideoPage && ((target && target.tagName === "IFRAME") || isEmbedIframe());
    const iframeSrc = (target && target.tagName === "IFRAME") ? (target.src || target.dataset.src || "") : (isEmbedIframe() ? location.href : "");
    const pageUrl = isIframe ? null : (isTopVideoPage ? (msnVideoUrl(target) || location.href) : await videoAddress(target));
    log("address to analyze:", pageUrl || "(none: will use the streams the player loaded)");

    // If target is an embedded player iframe, prioritize detected streams like IDM!
    if (isIframe) {
      const detected = (await send({ type: "detectedHere" })) || [];
      if (menu.hidden) return;
      const streams = detected.filter((s) => s.media);
      if (streams.length) {
        for (const s of streams.slice(0, 3)) {
          message("Reading the video stream this page is playing…", "", true);
          const ref = bestReferrer(s.page, iframeSrc);
          const fromStream = await send({ type: "formats", url: s.url, referrer: ref });
          if (menu.hidden) return;
          if (fromStream && fromStream.notRunning) {
            message("A-Z Downloader isn't running. Start it, then try again.", "bad");
            return;
          }
          if (fromStream && fromStream.options && fromStream.options.length) {
            fromStream.title = document.title || fromStream.title;
            fromStream.site = s.kind + " playing on this page";
            fromStream.referrer = ref;
            render(fromStream.streamUrl || s.url, fromStream);
            return;
          }
        }
      }
    }

    if (pageUrl && cache.has(pageUrl)) {
      const cached = cache.get(pageUrl);
      render(cached.streamUrl || pageUrl, cached);
      return;
    }

    let answer = null;
    if (pageUrl) {
      // Reuses an in-flight prefetch when one is running, so this is usually instant.
      answer = await fetchFormats(pageUrl).catch((e) => { log("formats request failed", e); return null; });
      log("app answered:", answer && (answer.options ? answer.options.length + " qualities" : answer.error || answer));
      if (menu.hidden) return;
      if (answer && answer.options && answer.options.length) {
        // The app may have resolved via the tab URL (player was in an iframe); download from that.
        render(answer.streamUrl || answer.pageUrl || pageUrl, answer);
        return;
      }
      if (answer && answer.notRunning) {
        message("A-Z Downloader isn't running. Start it, then try again.", "bad");
        return;
      }
      if (answer && answer.error && !(answer.options && answer.options.length) && /isn't running|Allow this browser|Still reading/i.test(answer.error)) {
        message(answer.error, "bad");
        return;
      }
      if (answer && answer.timedOut) {
        message("This is taking too long. The site may be slow or unsupported — try again, or play the video first.", "bad");
        return;
      }
    }

    // Facebook / Instagram: try the post the player says it is playing, then the player's own files.
    if (isMetaPage()) {
      const postUrl = await metaPostUrl();
      if (postUrl && postUrl !== pageUrl) {
        message("Reading the post this video belongs to…", "", true);
        const viaPost = await fetchFormats(postUrl).catch(() => null);
        if (menu.hidden) return;
        if (viaPost && viaPost.options && viaPost.options.length) {
          render(viaPost.streamUrl || postUrl, viaPost);
          return;
        }
      }
      const pair = await metaPair();
      if (menu.hidden) return;
      if (pair) {
        renderPlayerTracks(pair, answer);
        return;
      }
    }

    // The page itself couldn't be read: use what the player is actually playing, like IDM does.
    const detected = (await send({ type: "detectedHere" })) || [];
    if (menu.hidden) return;
    const streams = detected.filter((s) => s.media);
    const files = detected.filter((s) => !s.media);
    const own = target && target.tagName === "VIDEO" && directFile(target);
    if (own && !files.some((f) => f.url === own)) files.unshift({ url: own, kind: "MP4 Video", size: 0, page: location.href });

    // A master playlist is requested before its variants, so the first stream lists every quality.
    for (const s of streams.slice(0, 3)) {
      message("Reading the video stream this page is playing…", "", true);
      const ref = bestReferrer(s.page, iframeSrc);
      const fromStream = await send({ type: "formats", url: s.url, referrer: ref });
      if (menu.hidden) return;
      if (fromStream && fromStream.notRunning) {
        message("A-Z Downloader isn't running. Start it, then try again.", "bad");
        return;
      }
      if (fromStream && fromStream.options && fromStream.options.length) {
        fromStream.title = document.title || fromStream.title;
        fromStream.site = s.kind + " playing on this page";
        fromStream.referrer = ref;
        if (pageUrl) cache.set(pageUrl, Object.assign({}, fromStream, { streamUrl: s.url }));
        render(fromStream.streamUrl || s.url, fromStream);
        addFiles(files);
        return;
      }
    }
    if (files.length) {
      render(pageUrl || files[0].url, { title: document.title, site: "Video playing on this page", options: [] });
      addFiles(files);
      return;
    }
    message(streams.length
      ? "This page's video stream couldn't be read. It may be DRM-protected, which A-Z Downloader can't download."
      : (isGoogleVideoHost()
          ? "Google Drive didn't hand over this video yet. Refresh the page (F5), play the video for a few seconds, then click Download again."
          : "No downloadable video found yet. Start playing the video, then click Download again.")
        + (answer && answer.error ? " (" + answer.error + ")" : ""), "bad");
  }

  // Meta's video and audio files from the player, downloaded together and joined into one MP4 by the app.
  function renderPlayerTracks(pair, answer) {
    menu.replaceChildren();
    const head = el("div", "head");
    head.appendChild(el("div", "title", document.title));
    head.appendChild(el("div", "sub", "From the video playing on this page"));
    menu.appendChild(head);
    menu.appendChild(el("div", "group", "Video"));
    const q = pair.video.meta.quality;
    const label = (q ? q + "p " : "") + (pair.audio ? "MP4 with sound" : "MP4");
    const b = el("button", "item");
    b.appendChild(el("span", "", label));
    b.appendChild(el("span", "size", formatSize((pair.video.size || 0) + (pair.audio ? pair.audio.size || 0 : 0))));
    b.addEventListener("click", async () => {
      b.disabled = true;
      // A progressive file already has its sound: a plain file download. Otherwise the app joins the two tracks.
      const ok = pair.audio
        ? await send({
            type: "download", url: pair.video.url, audioUrl: pair.audio.url, title: document.title,
            choice: { label, format: "player", container: "mp4" }, referrer: location.href,
          })
        : await send({ type: "file", url: pair.video.url, referrer: location.href });
      message(ok ? "Downloading in A-Z Downloader: " + label : "Couldn't reach A-Z Downloader. Is it running?", ok ? "ok" : "bad");
      if (ok) setTimeout(closeMenu, 2200);
    });
    menu.appendChild(b);
    const site = /instagram/i.test(location.hostname) ? "Instagram" : /threads/i.test(location.hostname) ? "Threads" : "Facebook";
    menu.appendChild(el("div", "sub note", site + " didn't list this post's qualities" + (answer && answer.error ? " (" + answer.error + ")" : "") +
      ", so this is the quality the player is showing. Play it larger or at a higher quality first for a better file."));
  }

  // Plain video files the page loaded, offered as direct downloads.
  function addFiles(files) {
    if (!files.length) return;
    const foot = menu.querySelector(".foot");
    menu.insertBefore(el("div", "group", "Video files"), foot);
    const seen = new Set();
    files.filter((f) => {
      if (seen.has(f.url)) return false;
      seen.add(f.url);
      return true;
    }).slice(0, 6).forEach((f) => {
      const b = el("button", "item");
      b.appendChild(el("span", "", f.kind === "Video file" ? "This video file" : f.kind));
      b.appendChild(el("span", "size", formatSize(f.size)));
      b.addEventListener("click", async () => {
        b.disabled = true;
        const ok = await send({ type: "file", url: f.url, referrer: f.page || location.href });
        message(ok ? "Downloading in A-Z Downloader" : "Couldn't reach A-Z Downloader. Is it running?", ok ? "ok" : "bad");
        if (ok) setTimeout(closeMenu, 2200);
      });
      menu.insertBefore(b, foot);
    });
  }

  mainButton.addEventListener("click", openMenu);
  // Hovering the button is a strong signal: start finding qualities a moment before the click.
  mainButton.addEventListener("mouseenter", async () => {
    if (!target || !menu.hidden) return;
    try { await fetchFormats(await videoAddress(target)); } catch (e) { /* the click retries */ }
  });
  closeButton.addEventListener("click", () => {
    if (target) dismissed.add(target);
    closeMenu();
    host.style.display = "none";
  });

  // Everything is defined now: start following the videos on the page.
  tick();
})();
