using Game.Extensions;
using UnityEngine;

// The cloud-save rows on the game's SETTINGS page. A `partial` half of the
// original SettingsPopupView, so that none of Uken's decompiled source has to be
// copied into this repo -- patch_project.sh only adds the word `partial` and
// three one-line calls; everything below is ours.
//
// Two rows, appended after Reset Progress:
//
//     This device: Jul 9, 7:42 PM        [ UPLOAD  ]
//     Cloud: Jul 8, 9:15 PM              [ DOWNLOAD]
//
// A tap goes straight through UNLESS it would destroy the newer of the two
// copies, in which case the row restates what is about to be lost and the button
// becomes YES -- the same two-tap confirm the game already uses for Reset
// Progress (RESET / YOU SURE? / SUPER SURE?), so it needs no new modal.
//
// Both rows hide themselves entirely when no dojo answers, which is what makes a
// copy of this build safe to serve from anywhere else (GitHub Pages). The
// SAVE-FILE rows -- a plain browser download / file-picker restore -- appear in
// every browser: alone (slots 4/5) on the public site, where they are the only
// way a player can preserve their progress, and BELOW the cloud rows (slots 6/7)
// on the dojo, where they are how a save moves to the public site or into a bug
// report:
//
//     This device: Jul 9, 7:42 PM        [ DOWNLOAD]
//     Restore a save file                [ UPLOAD  ]
//
// Note DOWNLOAD/UPLOAD deliberately swap direction between the two row pairs:
// cloud rows speak dojo-relative ("upload to the cloud"), file rows speak
// browser-relative ("download a file"). Each is the wording a player expects of
// that feature. See DojoCloudSave.cs.
public partial class SettingsPopupView
{
	private SettingsToggleSectionView cloudUploadSection;

	private SettingsToggleSectionView cloudDownloadSection;

	private SettingsToggleSectionView fileExportSection;

	private SettingsToggleSectionView fileImportSection;

	private bool uploadArmed;

	private bool downloadArmed;

	private bool importArmed;

	private bool cloudBusy;

	private string cloudNotice = "";

	private string fileNotice = "";

	// Which row a transient message ("Uploading...", "Signed out") belongs on.
	private bool noticeOnDownloadRow;

	/// Called from Initialize(), just before ShowToggles().
	private void InitializeCloudSaveRows()
	{
		cloudUploadSection = CreateToggle("CloudUploadSection", "This device", CloudUpload, 4, "UPLOAD");
		cloudDownloadSection = CreateToggle("CloudDownloadSection", "Cloud", CloudDownload, 5, "DOWNLOAD");
		// Created in slots 4/5; RefreshCloudRows() moves them to 6/7 whenever the
		// cloud rows are occupying 4/5 (i.e. on the dojo).
		fileExportSection = CreateToggle("FileSaveExportSection", "This device", FileExport, 4, "DOWNLOAD");
		fileImportSection = CreateToggle("FileSaveImportSection", "Restore a save file", FileImport, 5, "UPLOAD");
		RefreshCloudRows();
		DojoCloudSave.Instance.Refresh(RefreshCloudRows);
	}

	/// Called from SetColors(). ToggleDarkMode() recolors only what it is told to;
	/// rows it never touches keep their light-mode text on a now-black background.
	private void SetCloudSaveColors(Color textColor, Color buttonBgColor, Color buttonTextColor)
	{
		if (cloudUploadSection != null)
		{
			cloudUploadSection.toggleLabel.color = textColor;
			cloudUploadSection.buttonView.SetButtonBGColor(buttonBgColor);
			cloudUploadSection.buttonView.SetButtonTextColor(buttonTextColor);
		}
		if (cloudDownloadSection != null)
		{
			cloudDownloadSection.toggleLabel.color = textColor;
			cloudDownloadSection.buttonView.SetButtonBGColor(buttonBgColor);
			cloudDownloadSection.buttonView.SetButtonTextColor(buttonTextColor);
		}
		if (fileExportSection != null)
		{
			fileExportSection.toggleLabel.color = textColor;
			fileExportSection.buttonView.SetButtonBGColor(buttonBgColor);
			fileExportSection.buttonView.SetButtonTextColor(buttonTextColor);
		}
		if (fileImportSection != null)
		{
			fileImportSection.toggleLabel.color = textColor;
			fileImportSection.buttonView.SetButtonBGColor(buttonBgColor);
			fileImportSection.buttonView.SetButtonTextColor(buttonTextColor);
		}
	}

	// Re-probe whenever the popup is opened: the cloud may have moved on since
	// startup (the player uploaded from their phone). Fires before Initialize on
	// the first activation, hence the null guard.
	private void OnEnable()
	{
		ResetCloudConfirms();
		if (cloudUploadSection != null)
		{
			RefreshCloudRows();
			DojoCloudSave.Instance.Refresh(RefreshCloudRows);
		}
	}

	private void RefreshCloudRows()
	{
		// A scene reload (Reset Progress) can destroy this popup while a request is
		// still in flight; the callback then lands on a dead object.
		if (this == null || cloudUploadSection == null || cloudDownloadSection == null)
		{
			return;
		}

		DojoCloudSave cloud = DojoCloudSave.Instance;
		bool present = cloud.state != DojoCloudSave.State.Absent;
		// File rows appear in ANY browser -- they are how a save moves between the
		// dojo, the public site, and a bug report. Alone in slots 4/5 where no dojo
		// answers (GitHub Pages); below the cloud rows in slots 6/7 where one does.
		// Hidden only while the first probe is still deciding which of those this
		// is, and on Android (absoluteURL is empty: no page, no picker).
		bool web = !string.IsNullOrEmpty(Application.absoluteURL);
		bool filesMode = web && cloud.state != DojoCloudSave.State.Probing;
		cloudUploadSection.gameObject.SetActive(present);
		cloudDownloadSection.gameObject.SetActive(present);
		if (fileExportSection != null)
		{
			fileExportSection.gameObject.SetActive(filesMode);
			fileImportSection.gameObject.SetActive(filesMode);
			if (filesMode)
			{
				float exportRow = present ? 6f : 4f;
				fileExportSection.gameObject.GetRectTransform().SetAnchoredPositionY(-80f * exportRow);
				fileImportSection.gameObject.GetRectTransform().SetAnchoredPositionY(-80f * (exportRow + 1f));
				RefreshFileRows();
			}
		}
		if (!present)
		{
			return;   // no dojo behind this origin -- the cloud does not exist here
		}

		if (cloud.state == DojoCloudSave.State.Unreachable)
		{
			// A dojo IS here; we just can't talk to it. Never silently hide.
			cloudUploadSection.toggleLabel.text = "Cloud: " + cloud.message;
			cloudUploadSection.SetButtonText("RETRY");
			cloudDownloadSection.gameObject.SetActive(false);
			return;
		}

		if (cloud.state == DojoCloudSave.State.Probing)
		{
			cloudUploadSection.toggleLabel.text = "Cloud: checking...";
			cloudUploadSection.SetButtonText("...");
			cloudDownloadSection.gameObject.SetActive(false);
			return;
		}

		long localSavedAt = DojoCloudSave.LocalSavedAt();
		string localText = (localSavedAt > 0L) ? DojoCloudSave.FormatStamp(localSavedAt) : "no save yet";
		string cloudText = cloud.cloudExists ? DojoCloudSave.FormatStamp(cloud.cloudSavedAt) : "no save yet";

		cloudUploadSection.toggleLabel.text = "This device: " + localText;
		cloudDownloadSection.toggleLabel.text = "Cloud: " + cloudText;
		cloudUploadSection.SetButtonText("UPLOAD");
		cloudDownloadSection.SetButtonText("DOWNLOAD");

		if (uploadArmed)
		{
			cloudUploadSection.toggleLabel.text = "Cloud save is NEWER. Overwrite it?";
			cloudUploadSection.SetButtonText("YES");
		}
		if (downloadArmed)
		{
			cloudDownloadSection.toggleLabel.text = "This device is NEWER. Overwrite it?";
			cloudDownloadSection.SetButtonText("YES");
		}

		SettingsToggleSectionView actingRow = noticeOnDownloadRow ? cloudDownloadSection : cloudUploadSection;
		if (cloudBusy)
		{
			actingRow.SetButtonText("...");
		}
		else if (cloudNotice.Length > 0)
		{
			actingRow.toggleLabel.text = cloudNotice;
		}
	}

	private void RefreshFileRows()
	{
		long localSavedAt = DojoCloudSave.LocalSavedAt();
		string localText = (localSavedAt > 0L) ? DojoCloudSave.FormatStamp(localSavedAt) : "no save yet";
		fileExportSection.toggleLabel.text = "This device: " + localText;
		fileExportSection.SetButtonText("DOWNLOAD");
		fileImportSection.toggleLabel.text = "Restore a save file";
		fileImportSection.SetButtonText("UPLOAD");
		if (importArmed)
		{
			fileImportSection.toggleLabel.text = "Replaces this device's save!";
			fileImportSection.SetButtonText("YES");
		}
		if (fileNotice.Length > 0)
		{
			fileExportSection.toggleLabel.text = fileNotice;
		}
	}

	/// Hand GameSave.bin to the browser as a download. Non-destructive, so no
	/// confirm; the browser's own download UI is the success feedback.
	private void FileExport()
	{
		AudioController.PlayAndDestroy("ClickSound", 0.2f);
		fileNotice = "";
		importArmed = false;
		DojoCloudSave.Instance.ExportToFile(OnFileExportDone);
		RefreshCloudRows();
	}

	private void OnFileExportDone(bool ok, string text)
	{
		if (this == null || fileExportSection == null)
		{
			return;
		}
		fileNotice = (ok ? "" : text);
		RefreshCloudRows();
	}

	/// Restore a save file. Destructive to the local save, and unlike the cloud
	/// rows we cannot compare timestamps before the file is picked -- so when a
	/// local save exists at all, arm the same two-tap confirm first. On success
	/// the page reloads; a cancelled picker is a no-op.
	private void FileImport()
	{
		AudioController.PlayAndDestroy("ClickSound", 0.2f);
		fileNotice = "";
		if (!importArmed && DojoCloudSave.LocalSavedAt() > 0L)
		{
			importArmed = true;
			RefreshCloudRows();
			return;
		}
		importArmed = false;
		RefreshCloudRows();
		DojoCloudSave.Instance.ImportFromFile();
	}

	private void CloudUpload()
	{
		if (cloudBusy)
		{
			return;
		}
		AudioController.PlayAndDestroy("ClickSound", 0.2f);
		DojoCloudSave cloud = DojoCloudSave.Instance;
		cloudNotice = "";
		noticeOnDownloadRow = false;

		if (cloud.state == DojoCloudSave.State.Unreachable)
		{
			StartCloudRefresh();   // the button reads RETRY in this state
			return;
		}
		if (cloud.state != DojoCloudSave.State.Ready)
		{
			return;
		}

		long localSavedAt = DojoCloudSave.LocalSavedAt();
		if (localSavedAt <= 0L)
		{
			cloudNotice = "Nothing saved on this device yet";
			RefreshCloudRows();
			return;
		}
		// Confirm ONLY when this would destroy a cloud save newer than what we send.
		if (!uploadArmed && cloud.cloudExists && cloud.cloudSavedAt > localSavedAt)
		{
			uploadArmed = true;
			downloadArmed = false;
			RefreshCloudRows();
			return;
		}

		uploadArmed = false;
		cloudBusy = true;
		RefreshCloudRows();
		cloud.Upload(OnCloudOperationDone);
	}

	private void CloudDownload()
	{
		if (cloudBusy)
		{
			return;
		}
		AudioController.PlayAndDestroy("ClickSound", 0.2f);
		DojoCloudSave cloud = DojoCloudSave.Instance;
		cloudNotice = "";
		noticeOnDownloadRow = true;

		if (cloud.state != DojoCloudSave.State.Ready)
		{
			return;
		}
		if (!cloud.cloudExists)
		{
			cloudNotice = "No cloud save yet";
			RefreshCloudRows();
			return;
		}

		long localSavedAt = DojoCloudSave.LocalSavedAt();
		// Confirm ONLY when this would destroy a local save newer than the cloud's.
		if (!downloadArmed && localSavedAt > cloud.cloudSavedAt)
		{
			downloadArmed = true;
			uploadArmed = false;
			RefreshCloudRows();
			return;
		}

		downloadArmed = false;
		cloudBusy = true;
		RefreshCloudRows();
		// On success the page reloads, so the callback only ever reports failure.
		cloud.Download(OnCloudOperationDone);
	}

	private void StartCloudRefresh()
	{
		cloudBusy = false;
		RefreshCloudRows();
		DojoCloudSave.Instance.Refresh(RefreshCloudRows);
	}

	private void OnCloudOperationDone(bool ok, string text)
	{
		if (this == null || cloudUploadSection == null)
		{
			return;
		}
		cloudBusy = false;
		cloudNotice = (ok ? "" : text);
		RefreshCloudRows();
	}

	/// Arming is per-visit: leaving the page (or the popup) disarms both buttons so
	/// a stray tap can never land on a primed overwrite.
	private void ResetCloudConfirms()
	{
		uploadArmed = false;
		downloadArmed = false;
		importArmed = false;
		cloudNotice = "";
		fileNotice = "";
		noticeOnDownloadRow = false;
	}
}
