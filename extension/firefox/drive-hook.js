// Runs in the page itself (MAIN world) on Google pages, before the page's own scripts.
// Like IDM, it watches what the video player receives: when Google Drive's player loads the list of
// streams it is allowed to play (the "playback" answer), a copy is handed to A-Z Downloader's content
// script. Nothing is changed or blocked; the page gets exactly the same answer.
(() => {
  if (window.__azdlDriveHook) return;
  window.__azdlDriveHook = true;

  const INTEREST = /workspacevideo|\/playback\b|get_video_info|\/drive\/media\/|\/videoplayer|youtubei\/v1\/player/i;
  const LOOKS_RIGHT = /formatStreamingData|progressiveTranscodes|adaptiveTranscodes|fmt_stream_map|"streamingData"/;

  function post(url, text) {
    try {
      if (!text || typeof text !== "string" || text.length > 6e6 || !LOOKS_RIGHT.test(text)) return;
      window.postMessage({ __azdlHook: 1, url: String(url || ""), text }, "*");
    } catch (e) { /* never disturb the page */ }
  }

  const realFetch = window.fetch;
  if (typeof realFetch === "function") {
    window.fetch = function (input, init) {
      const p = realFetch.apply(this, arguments);
      try {
        const url = typeof input === "string" ? input : (input && input.url) || String(input || "");
        if (INTEREST.test(url)) {
          p.then((r) => {
            try { r.clone().text().then((t) => post(url, t), () => {}); } catch (e) {}
          }, () => {});
        }
      } catch (e) {}
      return p;
    };
  }

  const XHR = window.XMLHttpRequest && window.XMLHttpRequest.prototype;
  if (XHR) {
    const open = XHR.open, send = XHR.send;
    XHR.open = function (method, url) {
      try { this.__azdlUrl = String(url); } catch (e) {}
      return open.apply(this, arguments);
    };
    XHR.send = function () {
      try {
        if (this.__azdlUrl && INTEREST.test(this.__azdlUrl)) {
          this.addEventListener("load", () => {
            try {
              let t = "";
              if (this.responseType === "" || this.responseType === "text") t = this.responseText;
              else if (this.responseType === "json") t = JSON.stringify(this.response);
              else if (this.responseType === "arraybuffer" && this.response) t = new TextDecoder().decode(this.response);
              post(this.__azdlUrl, t);
            } catch (e) {}
          });
        }
      } catch (e) {}
      return send.apply(this, arguments);
    };
  }
})();
