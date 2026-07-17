// Save-file export/import for copies of this build served OFF the dojo (GitHub
// Pages, or anywhere else). The cloud rows hide themselves there (DojoCloudSave
// reports Absent), so the settings page offers a plain file download/upload
// instead -- the only way a public player can preserve their progress across
// browsers, profile wipes, or devices.
//
// Same contract as everything else in this family: nothing here can throw into
// the game, and nothing is dojo-specific -- it works identically on the dojo,
// it just isn't shown there (the cloud rows are strictly better).
mergeInto(LibraryManager.library, {

  // Called once from DojoCloudSave.EnsureInstalled (Main.Awake). Captures the
  // Emscripten FS paths and defines window.__dojoApplySaveImport, which both the
  // file picker below and cloud_save_test.mjs (which has no picker) feed bytes
  // into. Mirrors the cloud download path exactly: suspend autosave writes,
  // overwrite GameSave.bin, stamp the sidecar with the file's own time, then
  // flush-and-reload via DojoReloadAfterSync (same library, callable directly).
  DojoInstallFileSave: function (savePathPtr, stampPathPtr) {
    try {
      var savePath = UTF8ToString(savePathPtr);
      var stampPath = UTF8ToString(stampPathPtr);
      window.__dojoApplySaveImport = function (bytes, lastModifiedMs) {
        var note = function (m) {
          try { Module.SendMessage('DojoCloudSave', 'RemoteNote', m); } catch (e) {}
        };
        try {
          // Stop the 60s autosave from writing the old in-memory state back
          // over the file between this write and the reload.
          Module.SendMessage('DojoCloudSave', 'SuspendForImport');
          FS.writeFile(savePath, bytes);
          // A downloaded file's lastModified is when the browser saved it, which
          // (export forces a save first) is when the game wrote it. Good enough
          // for the "which copy is newer" confirms; harmless if the file was
          // copied around since. 0/absent falls back to the save's own stamp.
          if (lastModifiedMs > 0) FS.writeFile(stampPath, String(lastModifiedMs));
          // Through RemoteNote, not console.log: the remote sink can't hear
          // console.*, which is how the 2026-07-16 import failure stayed dark.
          note('save file import: wrote ' + bytes.length + ' bytes (stamp '
            + lastModifiedMs + '); flushing + reloading');
          _DojoReloadAfterSync();
        } catch (e) {
          note('save file import FAILED before the flush: ' + e);
          try { Module.SendMessage('DojoCloudSave', 'ResumeAfterFailedImport'); } catch (e2) {}
        }
      };
    } catch (e) {
      console.error('[dojo] could not install file save:', e);
    }
  },

  // Hand GameSave.bin to the browser as a plain file download. The bytes are
  // also stashed on window.__dojoExportedSave so the headless test can assert
  // on them (it cannot observe a real download).
  DojoExportSaveFile: function (pathPtr, namePtr) {
    try {
      var path = UTF8ToString(pathPtr);
      var name = UTF8ToString(namePtr);
      var bytes = FS.readFile(path);   // Uint8Array
      window.__dojoExportedSave = { name: name, size: bytes.length, bytes: bytes };
      var blob = new Blob([bytes], { type: 'application/octet-stream' });
      var url = URL.createObjectURL(blob);
      var a = document.createElement('a');
      a.href = url;
      a.download = name;
      document.body.appendChild(a);
      a.click();
      document.body.removeChild(a);
      // Revoke late: Safari fetches the blob URL asynchronously after the click.
      setTimeout(function () { URL.revokeObjectURL(url); }, 60000);
      console.log('[dojo] save file export: ' + name + ' (' + bytes.length + ' bytes)');
    } catch (e) {
      console.error('[dojo] save file export failed:', e);
    }
  },

  // The debug-speed hotkey: backtick (`) toggles the dojo-only x100 speed mode.
  // Just a forwarder -- the gate (only when the dojo answered the probe) lives
  // in C#, so this is inert on the public site no matter who finds the key.
  // Was D originally; moved when D became combat hotkey slot 6 (QWE/ASD --
  // see BattleSkillsHotkeys.cs).
  DojoInstallDebugKey: function () {
    try {
      if (window.__dojoDebugKeyInstalled) return;
      window.__dojoDebugKeyInstalled = true;
      window.addEventListener('keydown', function (e) {
        if (e.key === '`' && !e.ctrlKey && !e.altKey && !e.metaKey) {
          var t = (e.target && e.target.tagName) || '';
          if (t === 'INPUT' || t === 'TEXTAREA') return;
          try { Module.SendMessage('DojoCloudSave', 'ToggleDebugSpeed'); } catch (err) {}
        }
      });
    } catch (e) {
      /* ignore */
    }
  },

  // Open a file picker and feed the chosen file into __dojoApplySaveImport.
  // Called from a settings-button tap, so the click() still carries the user
  // activation browsers require. A cancelled picker is simply a no-op -- the UI
  // never enters a busy state before a file is actually chosen.
  DojoImportSaveFile: function () {
    try {
      if (!window.__dojoApplySaveImport) {
        console.warn('[dojo] file import not installed');
        return;
      }
      var input = document.createElement('input');
      input.type = 'file';
      input.accept = '.bin,application/octet-stream';
      input.style.cssText = 'position:fixed;left:-9999px;top:0;';
      input.addEventListener('change', function () {
        var f = input.files && input.files[0];
        if (input.parentNode) input.parentNode.removeChild(input);
        if (!f) return;
        var apply = function (buf) {
          window.__dojoApplySaveImport(new Uint8Array(buf), f.lastModified || 0);
        };
        if (f.arrayBuffer) {
          f.arrayBuffer().then(apply).catch(function (e) {
            console.error('[dojo] could not read the chosen file:', e);
          });
        } else {
          // Older Safari: no Blob.arrayBuffer.
          var r = new FileReader();
          r.onload = function () { apply(r.result); };
          r.onerror = function () { console.error('[dojo] could not read the chosen file'); };
          r.readAsArrayBuffer(f);
        }
      });
      document.body.appendChild(input);
      input.click();
    } catch (e) {
      console.error('[dojo] file import failed to open picker:', e);
    }
  }
});
