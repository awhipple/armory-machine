// Unity WebGL keeps Application.persistentDataPath in an in-memory Emscripten
// filesystem (MEMFS) mirrored to IndexedDB. It auto-syncs for PlayerPrefs, but
// NOT for raw File.* writes -- which is all SaveManager does. Without an
// explicit FS.syncfs the save lives in RAM and dies with the tab.
//
// Unity's own flush-on-quit doesn't help either: OnApplicationQuit is documented
// as not firing on browser tab close.
mergeInto(LibraryManager.library, {

  // Push MEMFS -> IndexedDB. Called after every SaveManager write.
  DojoSyncFS: function () {
    try {
      if (typeof FS === 'undefined' || typeof FS.syncfs !== 'function') {
        console.warn('[dojo] no FS.syncfs; save will not persist');
        return;
      }
      FS.syncfs(false, function (err) {
        if (err) console.error('[dojo] syncfs failed:', err);
      });
    } catch (e) {
      console.error('[dojo] syncfs threw:', e);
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
