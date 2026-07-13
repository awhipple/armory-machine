// Browser side of DojoRemoteLog. Buffers log lines and ships them to the dojo in
// small batches, best-effort. See DojoRemoteLog.cs for the why and the safety
// contract. Nothing here is allowed to throw into the game.
mergeInto(LibraryManager.library, {

  // endpoint = the sibling `debug-log` URL (from C#); session = a per-load id.
  DojoRemoteLogInstall: function (endpointPtr, sessionPtr) {
    try {
      if (window.__dojoRemoteLog) return;
      var endpoint = UTF8ToString(endpointPtr);
      var session = UTF8ToString(sessionPtr);

      var S = {
        endpoint: endpoint,
        session: session,
        buf: [],
        seq: 0,
        dropped: 0,
        disabled: false,       // set once the server says "not here" (404)
        inFlight: false,
        MAX_BUF: 400,          // hard cap so a log storm can't grow unbounded
        MAX_MSG: 4000,         // truncate any single message
        FLUSH_AT: 40,          // flush eagerly once this many are queued
      };
      window.__dojoRemoteLog = S;

      var clip = function (s) {
        if (typeof s !== 'string') { try { s = String(s); } catch (e) { s = '<unstringable>'; } }
        return (s.length > S.MAX_MSG) ? (s.slice(0, S.MAX_MSG) + '...[+' + (s.length - S.MAX_MSG) + ']') : s;
      };

      // Shared by the C# bridge and the JS error hooks below.
      window.__dojoRemoteLogPush = function (level, msg, stack) {
        if (S.disabled) return;
        if (S.buf.length >= S.MAX_BUF) { S.dropped++; return; }
        S.buf.push({ n: ++S.seq, t: Date.now(), level: level, msg: clip(msg), stack: clip(stack || '') });
        if (S.buf.length >= S.FLUSH_AT) flush(false);
      };

      var flush = function (useBeacon) {
        if (S.disabled || S.inFlight || S.buf.length === 0) return;
        var batch = S.buf;
        S.buf = [];
        var dropped = S.dropped; S.dropped = 0;
        var payload = JSON.stringify({ session: S.session, dropped: dropped, entries: batch });

        // Final flush on page-hide: fire-and-forget via sendBeacon, which the
        // browser delivers even as the tab is torn down (same path save-on-hide
        // relies on). Cookies ride along automatically on a same-origin beacon.
        if (useBeacon && navigator.sendBeacon) {
          try { navigator.sendBeacon(S.endpoint, new Blob([payload], { type: 'application/json' })); }
          catch (e) { /* ignore */ }
          return;
        }

        S.inFlight = true;
        fetch(S.endpoint, {
          method: 'POST',
          credentials: 'include',                 // carry the Access session
          headers: { 'Content-Type': 'application/json' },
          body: payload,
          keepalive: true,
        }).then(function (r) {
          S.inFlight = false;
          // 404 => no dojo behind this origin, or the gateway flag is OFF. Either
          // way, stop for this session; a later page load re-offers.
          if (r.status === 404) { S.disabled = true; S.buf = []; return; }
          // Other failures (e.g. an expired Access session answering 401/0) are
          // transient: keep buffering, try again on the next tick.
        }).catch(function () {
          S.inFlight = false;   // network blip: the batch is lost, but the game is fine
        });
      };
      S.flush = flush;

      // Uncaught JS + wasm aborts usually surface here; capture them too.
      window.addEventListener('error', function (e) {
        try {
          var m = e && e.message ? e.message : 'error';
          var st = (e && e.error && e.error.stack) ? e.error.stack
                 : ((e && e.filename) ? (e.filename + ':' + e.lineno + ':' + e.colno) : '');
          window.__dojoRemoteLogPush('JSError', m, st);
        } catch (x) { /* ignore */ }
      });
      window.addEventListener('unhandledrejection', function (e) {
        try {
          var reason = e && e.reason;
          var m = (reason && reason.message) ? reason.message : String(reason);
          var st = (reason && reason.stack) ? reason.stack : '';
          window.__dojoRemoteLogPush('JSRejection', m, st);
        } catch (x) { /* ignore */ }
      });

      // Periodic drain, plus a best-effort final flush when the tab goes away.
      setInterval(function () { flush(false); }, 5000);
      document.addEventListener('visibilitychange', function () {
        if (document.visibilityState === 'hidden') flush(true);
      });
      window.addEventListener('pagehide', function () { flush(true); });

      // Record that logging is live -- itself a useful "the session started" marker.
      window.__dojoRemoteLogPush('Info', '[dojo] remote log session started', '');
    } catch (e) {
      /* never let logging break startup */
    }
  },

  // Called from C# for every Unity log line.
  DojoRemoteLogPush: function (levelPtr, msgPtr, stackPtr) {
    try {
      if (!window.__dojoRemoteLogPush) return;
      window.__dojoRemoteLogPush(UTF8ToString(levelPtr), UTF8ToString(msgPtr), UTF8ToString(stackPtr));
    } catch (e) { /* ignore */ }
  }
});
