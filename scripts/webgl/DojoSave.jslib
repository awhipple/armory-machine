// Unity WebGL keeps Application.persistentDataPath in an in-memory Emscripten
// filesystem (MEMFS) mirrored to IndexedDB. It auto-syncs for PlayerPrefs, but
// NOT for raw File.* writes -- which is all SaveManager does. Without an
// explicit FS.syncfs the save lives in RAM and dies with the tab.
//
// Unity's own flush-on-quit doesn't help either: OnApplicationQuit is documented
// as not firing on browser tab close.
mergeInto(LibraryManager.library, {

  // Push MEMFS -> IndexedDB. Called after every SaveManager write.
  //
  // Slow or failed flushes are reported through Unity (RemoteNote -> Debug.Log
  // -> remote sink): a flush that silently never lands means an idle game is
  // quietly not saving, which is exactly what happened live on 2026-07-16.
  DojoSyncFS: function () {
    try {
      if (typeof FS === 'undefined' || typeof FS.syncfs !== 'function') {
        console.warn('[dojo] no FS.syncfs; save will not persist');
        return;
      }
      var note = function (m) {
        try { Module.SendMessage('DojoCloudSave', 'RemoteNote', m); } catch (e) {}
      };
      var t0 = Date.now();
      var landed = false;
      FS.syncfs(false, function (err) {
        landed = true;
        var ms = Date.now() - t0;
        if (err) note('syncfs FAILED after ' + ms + 'ms: ' + err);
        else if (ms > 3000) note('syncfs slow: ' + ms + 'ms');
      });
      setTimeout(function () {
        if (!landed) note('syncfs still pending after 10s -- saves may not be persisting');
      }, 10000);
    } catch (e) {
      console.error('[dojo] syncfs threw:', e);
    }
  },

  // Save the game when the tab goes away. The autosave timer only fires every
  // SAVE_GAME_INTERVAL (60s), so closing or refreshing the tab used to throw away
  // up to a minute of progress -- and OnApplicationQuit, Unity's own hook for
  // this, is documented as never firing on a browser tab close.
  //
  // visibilitychange->hidden is the last moment a browser reliably runs script:
  // beforeunload/unload are simply never delivered when a mobile browser kills a
  // backgrounded tab. pagehide is a backstop for the desktop reload case. Both
  // are idempotent -- a double save is harmless, a missed one costs progress.
  //
  // SaveManager.SaveToDisk already calls DojoSyncFS on the way out, so the write
  // reaches IndexedDB rather than dying in MEMFS with the tab.
  DojoInstallUnloadSave: function () {
    try {
      if (window.__dojoUnloadSaveInstalled) return;
      window.__dojoUnloadSaveInstalled = true;
      var save = function () {
        try {
          Module.SendMessage('DojoCloudSave', 'SaveOnHide');
        } catch (e) {
          console.error('[dojo] save-on-hide failed:', e);
        }
      };
      document.addEventListener('visibilitychange', function () {
        if (document.visibilityState === 'hidden') save();
      });
      window.addEventListener('pagehide', save);
      console.log('[dojo] save-on-hide installed');
    } catch (e) {
      console.error('[dojo] could not install save-on-hide:', e);
    }
  },

  // Focus/visibility hooks: two things the original Android app got from the OS
  // for free and a browser never delivers to Unity (this build registers no
  // visibilitychange callback, and runInBackground=1 means even focus loss
  // doesn't pause it):
  //
  // 1. AUDIO. A backgrounded tab keeps its WebAudio thread alive, so the game
  //    kept dinging from a pinned tab. Mute whenever the tab is hidden OR the
  //    window unfocused; restore on return. Player request (2026-07-16).
  //    A later player asked for the opposite -- lo-fi machinery from a
  //    background tab -- so the mute is now skippable via the "Background
  //    Audio" settings row. The C# side (SetAudioFocus) owns that check; this
  //    hook always reports the raw focus state.
  //
  // 2. OFFLINE CREDIT ON TAB RETURN. A hidden tab's main loop is frozen (rAF
  //    stops), and without this hook the hidden hours were simply LOST -- the
  //    game only credits paused time on page load or OnApplicationPause(false),
  //    which never fires on WebGL. The save-on-hide listener above already
  //    stamps pausedDateTime at the moment of hiding; on visibility return this
  //    drives the game's own pause-resume path so the gap is credited exactly
  //    as if the app had been closed and reopened -- "intended to be closed
  //    between sessions" now includes "parked in a background tab".
  //
  // Credit fires ONLY on hidden->visible. Mere focus loss (another window on
  // top, tab still visible) leaves the loop running, so crediting there would
  // double-count time that was simulated live.
  DojoInstallFocusHooks: function () {
    try {
      if (window.__dojoFocusHooksInstalled) return;
      window.__dojoFocusHooksInstalled = true;
      var applyAudio = function () {
        var on = !document.hidden && document.hasFocus();
        try { Module.SendMessage('DojoCloudSave', 'SetAudioFocus', on ? 1 : 0); } catch (e) {}
      };
      window.addEventListener('focus', applyAudio);
      window.addEventListener('blur', applyAudio);
      document.addEventListener('visibilitychange', function () {
        applyAudio();
        if (!document.hidden) {
          try { Module.SendMessage('DojoCloudSave', 'CreditHiddenTime'); } catch (e) {}
        }
      });
      applyAudio();   // adopt the state the page loaded in
      console.log('[dojo] focus hooks installed');
    } catch (e) {
      console.error('[dojo] could not install focus hooks:', e);
    }
  },

  // Flush MEMFS -> IndexedDB and only THEN reload the page. Used after pulling a
  // cloud save down over the local one, and by the file import: FS.syncfs is
  // asynchronous, so a plain location.reload() races it and would throw away
  // the save we just wrote.
  //
  // Reloading (rather than re-hydrating the live game) is deliberate -- it makes
  // the running Main's in-memory state irrelevant, so its 60s autosave can't
  // overwrite the file we just downloaded.
  //
  // History: this used to reload after a flat 4s whether or not the flush had
  // completed. On 2026-07-16 the maintainer's browser stalled the IndexedDB transaction
  // past 4s on every import attempt, and the premature reload discarded the
  // imported save each time -- silently, because the failure lines were plain
  // console.* which the remote sink can't hear. Now: reload the moment the
  // flush confirms; retry the flush at 8s; give up (and say so through the
  // sink) only after 30s. A slow flush costs seconds, a discarded one costs
  // the save.
  DojoReloadAfterSync: function () {
    var reload = function () { try { location.reload(); } catch (e) {} };
    var note = function (m) {
      try { Module.SendMessage('DojoCloudSave', 'RemoteNote', m); } catch (e) {}
    };
    try {
      if (typeof FS === 'undefined' || typeof FS.syncfs !== 'function') {
        console.warn('[dojo] no FS.syncfs; reloading without a flush');
        reload();
        return;
      }
      var t0 = Date.now();
      var done = false;
      var once = function (how) {
        if (done) return;
        done = true;
        note('reload-after-sync: ' + how + ' after ' + (Date.now() - t0) + 'ms');
        reload();
      };
      var attempt = function (label) {
        FS.syncfs(false, function (err) {
          if (err) { note('reload-after-sync: ' + label + ' flush error: ' + err); once(label + '-error'); }
          else once(label + '-flushed');
        });
      };
      attempt('flush');
      setTimeout(function () {
        if (done) return;
        note('reload-after-sync: flush still pending at 8s; retrying');
        attempt('retry');
      }, 8000);
      setTimeout(function () {
        if (done) return;
        note('reload-after-sync: GIVING UP at 30s -- the written save may not persist');
        once('timeout');
      }, 30000);
    } catch (e) {
      console.error('[dojo] reload-after-sync threw:', e);
      reload();
    }
  },

  // Ask the browser not to evict our IndexedDB under storage pressure.
  // Best-effort: unsupported or denied is fine, the save still works.
  DojoPersistRequest: function () {
    try {
      if (navigator.storage && navigator.storage.persist) {
        navigator.storage.persist().then(function (granted) {
          console.log('[dojo] persistent storage granted:', granted);
        });
      }
    } catch (e) {
      /* ignore */
    }
  }
});
