using Game.Extensions;
using UnityEngine;

// The cloud-save rows on the game's SETTINGS page. A `partial` half of the
// original SettingsPopupView, so that none of Uken's decompiled source has to be
// copied into this repo -- patch_project.sh only adds the word `partial` and
// three one-line calls; everything below is ours.
//
// Two rows, appended after Reset Progress:
//
//     This device: Jul 9, 7:42 PM        [ TO CLOUD ]
//     Cloud: Jul 8, 9:15 PM              [FROM CLOUD]
//
// A tap goes straight through UNLESS it would destroy the newer of the two
// copies, in which case the row restates what is about to be lost and the button
// becomes YES -- the same two-tap confirm the game already uses for Reset
// Progress (RESET / YOU SURE? / SUPER SURE?), so it needs no new modal.
//
// The cloud rows hide themselves entirely when no dojo answers, which is what
// makes a copy of this build safe to serve from anywhere else (GitHub Pages).
// The SAVE-FILE row -- a plain browser download / file-picker restore -- appears
// in every browser: alone (slot 4) on the public site, where it is the only way
// a player can preserve their progress, and BELOW the cloud rows (slot 6, popup
// stretched +80 to make room) on the dojo, where it is how a save moves to the
// public site or into a bug report:
//
//     This device: Jul 9, 7:42 PM          [ TO CLOUD ]
//     Cloud: Jul 8, 9:15 PM                [FROM CLOUD]
//     Save file                     [EXPORT] [IMPORT]
//
// The vocabularies are deliberately disjoint (TO/FROM CLOUD vs EXPORT/IMPORT):
// an earlier draft said UPLOAD/DOWNLOAD on both pairs and the maintainer found it
// genuinely confusing which was which. See DojoCloudSave.cs.
//
// There is also a "Background Audio" row (web only, off by default) -- the
// opt-out of the background-tab mute (see DojoCloudSave.SetAudioFocus). It sits
// directly under Toggle Sound so the two audio rows read as a pair, which slides
// the original Dark Mode / Credits / Reset rows down one slot. Full web layout:
//
//     0  Toggle Sound            [TURN OFF]
//     1  Background Audio        [TURN ON ]      <- web only
//     2  Toggle Dark Mode        [TURN ON ]
//     3  Show Credits            [  SHOW  ]
//     4  Reset Progress          [ RESET  ]
//     5  This device: Jul 9, 7:42 PM        [ TO CLOUD ]   <- dojo only
//     6  Cloud: Jul 8, 9:15 PM              [FROM CLOUD]   <- dojo only
//     7  Save file                   [EXPORT] [IMPORT]     <- slot 5 off-dojo
//
// The popup was drawn for six rows; SizePopupForRows() grows it from the live
// row count (8 on the dojo, 6 elsewhere), so added rows can never spill again.
// On Android none of this runs and the original four-row popup is untouched.
public partial class SettingsPopupView
{
	// Two side-by-side buttons must share the row with its label; the prefab's
	// single 190-wide button leaves no room for a second, so both shrink.
	private const float FILE_BUTTON_WIDTH = 135f;

	private const float FILE_BUTTON_GAP = 10f;

	private SettingsToggleSectionView bgAudioSection;

	private SettingsToggleSectionView cloudUploadSection;

	private SettingsToggleSectionView cloudDownloadSection;

	private SettingsToggleSectionView fileSection;

	// The IMPORT button: a runtime clone of the row's own (EXPORT) button. The
	// prefab's TouchArea EventTrigger targets the button view inside the cloned
	// subtree, so Instantiate remaps it and the clone is fully functional.
	private AbstractButtonView fileImportButton;

	private bool uploadArmed;

	private bool downloadArmed;

	private bool importArmed;

	private bool cloudBusy;

	private float popupBaseHeight;

	private string cloudNotice = "";

	private string fileNotice = "";

	// Which row a transient message ("Uploading...", "Signed out") belongs on.
	private bool noticeOnDownloadRow;

	/// Called from Initialize(), just before ShowToggles().
	private void InitializeCloudSaveRows()
	{
		// Background Audio goes under Toggle Sound; the three original rows
		// below it move down one slot. Web only -- on Android there is no tab
		// to background, and the original popup stays byte-for-byte.
		if (!string.IsNullOrEmpty(Application.absoluteURL))
		{
			bgAudioSection = CreateToggle("BackgroundAudioSection", "Background Audio",
				ToggleBackgroundAudio, 1, GetTextForAudioStatus(DojoCloudSave.BackgroundAudioEnabled));
			darkModeToggleSection.gameObject.GetRectTransform().SetAnchoredPositionY(-80f * 2f);
			creditsToggleSection.gameObject.GetRectTransform().SetAnchoredPositionY(-80f * 3f);
			resetProgressSection.gameObject.GetRectTransform().SetAnchoredPositionY(-80f * 4f);
		}

		cloudUploadSection = CreateToggle("CloudUploadSection", "This device", CloudUpload, 5, "TO CLOUD");
		cloudDownloadSection = CreateToggle("CloudDownloadSection", "Cloud", CloudDownload, 6, "FROM CLOUD");

		// One row, two buttons: [EXPORT] [IMPORT]. Created in slot 5;
		// RefreshCloudRows() moves it to 7 whenever the cloud rows occupy 5/6.
		fileSection = CreateToggle("FileSaveSection", "Save file", FileExport, 5, "EXPORT");
		RectTransform exportRect = (RectTransform)fileSection.buttonView.transform;
		exportRect.sizeDelta = new Vector2(FILE_BUTTON_WIDTH, exportRect.sizeDelta.y);
		GameObject importGo = UnityEngine.Object.Instantiate(
			fileSection.buttonView.gameObject, fileSection.buttonView.transform.parent);
		importGo.name = "FileImportButton";
		fileImportButton = importGo.GetComponent<AbstractButtonView>();
		fileImportButton.Initialize(FileImport);   // the Action is not serialized, so the clone starts unwired
		// The prefab's button is flush right (pivot 1, x=0): keep the clone there
		// as IMPORT and slide the original (EXPORT) left of it.
		exportRect.anchoredPosition -= new Vector2(FILE_BUTTON_WIDTH + FILE_BUTTON_GAP, 0f);
		SetImportButtonText("IMPORT");

		RefreshCloudRows();
		DojoCloudSave.Instance.Refresh(RefreshCloudRows);
	}

	private void SetImportButtonText(string text)
	{
		fileImportButton.textGraphics[0].text = text;
	}

	/// The "Background Audio" toggle: opt out of the background-tab mute so the
	/// machinery keeps sounding from a background tab (see DojoCloudSave).
	private void ToggleBackgroundAudio()
	{
		AudioController.PlayAndDestroy("ClickSound", 0.2f);
		bool on = !DojoCloudSave.BackgroundAudioEnabled;
		DojoCloudSave.Instance.SetBackgroundAudio(on ? 1 : 0);
		bgAudioSection.SetButtonText(GetTextForAudioStatus(on));
	}

	/// Called from SetColors(). ToggleDarkMode() recolors only what it is told to;
	/// rows it never touches keep their light-mode text on a now-black background.
	private void SetCloudSaveColors(Color textColor, Color buttonBgColor, Color buttonTextColor)
	{
		if (bgAudioSection != null)
		{
			bgAudioSection.toggleLabel.color = textColor;
			bgAudioSection.buttonView.SetButtonBGColor(buttonBgColor);
			bgAudioSection.buttonView.SetButtonTextColor(buttonTextColor);
		}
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
		if (fileSection != null)
		{
			fileSection.toggleLabel.color = textColor;
			fileSection.buttonView.SetButtonBGColor(buttonBgColor);
			fileSection.buttonView.SetButtonTextColor(buttonTextColor);
			fileImportButton.SetButtonBGColor(buttonBgColor);
			fileImportButton.SetButtonTextColor(buttonTextColor);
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
		// The file row appears in ANY browser -- it is how a save moves between the
		// dojo, the public site, and a bug report. Alone in slot 4 where no dojo
		// answers (GitHub Pages); below the cloud rows in slot 6 where one does.
		// Hidden only while the first probe is still deciding which of those this
		// is, and on Android (absoluteURL is empty: no page, no picker).
		bool web = !string.IsNullOrEmpty(Application.absoluteURL);
		bool filesMode = web && cloud.state != DojoCloudSave.State.Probing;
		cloudUploadSection.gameObject.SetActive(present);
		cloudDownloadSection.gameObject.SetActive(present);
		// 8 rows when a dojo answers (originals 0-4 + cloud 5/6 + file 7),
		// 6 elsewhere on the web (originals 0-4 + file 5). Both arguments are
		// no-ops on Android (present is false there and 6 rows need no growth).
		SizePopupForRows(present ? 8 : 6);
		if (bgAudioSection != null)
		{
			// Resync on every refresh: the pref can move under an open popup
			// (the headless test drives SetBackgroundAudio directly).
			bgAudioSection.SetButtonText(GetTextForAudioStatus(DojoCloudSave.BackgroundAudioEnabled));
		}
		if (fileSection != null)
		{
			fileSection.gameObject.SetActive(filesMode);
			if (filesMode)
			{
				fileSection.gameObject.GetRectTransform().SetAnchoredPositionY(-80f * (present ? 7f : 5f));
				RefreshFileRow();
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
		cloudUploadSection.SetButtonText("TO CLOUD");
		cloudDownloadSection.SetButtonText("FROM CLOUD");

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

	/// The popup was drawn around six 80px rows: its toggles area is 540px, so
	/// rows 0-5 fit with slack and slot 6 pokes ~20px out (the maintainer watched it
	/// spill before this existed as a one-shot +80 stretch). Sizing is now
	/// COMPUTED from the row count -- base height plus a row height per row
	/// past six -- so the next added row cannot reintroduce the overflow.
	/// Every layer between the popup and the rows is stretch-anchored and
	/// follows; the popup is center-anchored on a 1280-reference-height canvas,
	/// so even 8 rows (860px) keep ~185px of margin. Idempotent: absolute
	/// height from a latched base, safe on every refresh.
	private void SizePopupForRows(int rows)
	{
		RectTransform popup = (RectTransform)bgImage.transform.parent;
		if (popupBaseHeight == 0f)
		{
			popupBaseHeight = popup.sizeDelta.y;
		}
		float height = popupBaseHeight + 80f * Mathf.Max(0, rows - 6);
		if (popup.sizeDelta.y != height)
		{
			popup.sizeDelta = new Vector2(popup.sizeDelta.x, height);
		}
	}

	private void RefreshFileRow()
	{
		fileSection.toggleLabel.text = "Save file";
		fileSection.SetButtonText("EXPORT");
		SetImportButtonText(importArmed ? "YES" : "IMPORT");
		// The armed confirm needs the label space: EXPORT yields for that beat.
		fileSection.buttonView.gameObject.SetActive(!importArmed);
		if (importArmed)
		{
			fileSection.toggleLabel.text = "Replaces this device's save!";
		}
		else if (fileNotice.Length > 0)
		{
			fileSection.toggleLabel.text = fileNotice;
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
		if (this == null || fileSection == null)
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
