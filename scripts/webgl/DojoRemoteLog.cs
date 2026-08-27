using System;
using UnityEngine;

// Remote debug logging for the dojo. Forwards this build's console output --
// every Unity Debug.Log/Warning/Error/Exception (with stack traces) plus uncaught
// JS/wasm errors -- to a per-user sink on the gateway, so a crash that a release
// WebGL build otherwise reports as `undefined` can be read server-side AFTER the
// fact. The maintainer can't open devtools on their phone; this is how we see what their
// device actually did.
//
// It reuses the cloud-save conventions exactly, so it is safe to ship anywhere:
//
// 1. NO DOJO ADDRESS IS BAKED IN. The endpoint is derived at runtime from
//    Application.absoluteURL as a sibling `debug-log` path (same trick as
//    DojoCloudSave). The build can be published to GitHub Pages without leaking
//    where the dojo lives.
//
// 2. IT SELF-DISABLES. Off the web (editor / Android) absoluteURL is empty and
//    nothing installs. Served from somewhere with no dojo -- or with the gateway's
//    DOJO_REMOTE_LOG flag OFF -- the first POST 404s and the JS side stops trying
//    for the rest of the session. So this costs nothing when it isn't wanted.
//
// 3. IT NEVER AFFECTS GAMEPLAY. All the work is on the JS side (buffered, batched,
//    best-effort). A failed POST is swallowed. The game does not wait on it.
//
// The on/off switch lives on the GATEWAY (env flag), not here, so the same shipped
// build can have logging turned off later with no rebuild -- the client keeps
// offering logs and the server simply declines them.
public static class DojoRemoteLog
{
	private static bool installed;

#if UNITY_WEBGL && !UNITY_EDITOR
	[System.Runtime.InteropServices.DllImport("__Internal")]
	private static extern void DojoRemoteLogInstall(string endpoint, string session);

	[System.Runtime.InteropServices.DllImport("__Internal")]
	private static extern void DojoRemoteLogPush(string level, string message, string stack);
#else
	private static void DojoRemoteLogInstall(string endpoint, string session) { }
	private static void DojoRemoteLogPush(string level, string message, string stack) { }
#endif

	/// Called once from Main.Awake, as early as possible so startup errors are
	/// captured too. Wires Unity's log stream to the JS buffer and installs the
	/// page-level error hooks. No-ops off the web.
	public static void EnsureInstalled()
	{
		if (installed)
		{
			return;
		}
		installed = true;
		string endpoint = Endpoint();
		if (endpoint == null)
		{
			return;   // editor / Android / no page URL: nothing to talk to
		}
		try
		{
			DojoRemoteLogInstall(endpoint, Guid.NewGuid().ToString("N"));
			// Route every Unity log line (with its stack) into the same JS buffer.
			Application.logMessageReceived += OnLog;
			Debug.Log("[dojo] remote log installed -> " + endpoint);
		}
		catch (Exception e)
		{
			// Logging must never break the game. If the plugin isn't present
			// (e.g. a non-WebGL build path), just carry on silently.
			Debug.LogWarning("[dojo] remote log not installed: " + e.Message);
		}
	}

	private static void OnLog(string condition, string stackTrace, LogType type)
	{
		try
		{
			DojoRemoteLogPush(type.ToString(), condition, stackTrace ?? "");
		}
		catch
		{
			// Swallow: a logging failure must not cascade into the log handler.
		}
	}

	/// The sink endpoint as a sibling of the page we were served from, or null when
	/// there is no page URL (editor / Android). Mirrors DojoCloudSave.Endpoint but
	/// resolves to `<dir>/debug-log` instead of `<dir>/cloud`.
	private static string Endpoint()
	{
		string url = Application.absoluteURL;
		if (string.IsNullOrEmpty(url))
		{
			return null;
		}
		int cut = url.IndexOfAny(new char[2] { '?', '#' });
		if (cut >= 0)
		{
			url = url.Substring(0, cut);
		}
		if (!url.EndsWith("/"))
		{
			string last = url.Substring(url.LastIndexOf('/') + 1);
			if (last.IndexOf('.') < 0)
			{
				url += "/";
			}
		}
		int slash = url.LastIndexOf('/');
		if (slash < 0)
		{
			return null;
		}
		return url.Substring(0, slash + 1) + "debug-log";
	}
}
