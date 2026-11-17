mergeInto(LibraryManager.library, {
  FlushGameSave: function() {
    // Unity's virtual filesystem must reach IndexedDB before the tab is closed.
    if (Module.ehSaveSyncing) { Module.ehSaveAgain = true; return; }
    var flush = function() {
      Module.ehSaveSyncing = true;
      Module.ehSaveAgain = false;
      FS.syncfs(false, function(error) {
        Module.ehSaveSyncing = false;
        if (error) console.warn('[Save] Browser storage sync failed: ' + error);
        if (Module.ehSaveAgain) flush();
      });
    };
    flush();
  }
});
