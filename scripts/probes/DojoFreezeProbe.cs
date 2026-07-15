// A PROBE, not shipped code. patch_project.sh does NOT copy this; nothing in the
// build references it. To use it:
//
//   cp scripts/probes/DojoFreezeProbe.cs unity-work/Assets/Scripts/Assembly-CSharp/
//   UNITY_BUILD_DEV=1 ./scripts/unity_build_webgl.sh        # detached! (see notes)
//   node scripts/webgl_console.mjs unity-work/build/webgl-dev 150
//   rm unity-work/Assets/Scripts/Assembly-CSharp/DojoFreezeProbe.cs*  # BEFORE any release build
//
// Purpose: catch the Crater-Wall-after-boss freeze at its now-suspected root.
// Remote debug logs (gateway debug_logs, 2026-07-14) show the production build
// throwing, at battle-end save time:
//
//   SerializationException: Type 'UnityEngine.ScriptableObject' ... is not
//   marked as serializable.
//
// i.e. a UnityEngine.Object (JobData is the only [Serializable] ScriptableObject
// in the game) is reachable from MainSaveState when SaveManager.SaveToDisk runs.
// SaveToDisk only catches IOException, so this escapes, truncates GameSave.bin
// (FileMode.Create happened before the throw) and aborts the rest of whatever
// frame work followed. Static analysis could not find the aliasing path, so this
// probe plays the REAL reported sequence -- Crater Wall, Crater Wall, boss
// (Aggressive Dingo), Crater Wall again -- and after every battle:
//
//   1. builds the same MainSaveState SaveState() would build,
//   2. reflectively graph-walks it and prints the exact field path of every
//      reachable UnityEngine.Object,
//   3. test-serializes it to a MemoryStream and prints the outcome.
//
// Output is tagged [FREEZEPROBE]; read it via scripts/webgl_console.mjs.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization.Formatters.Binary;
using Game.Battle;
using UnityEngine;

public class DojoFreezeProbe : MonoBehaviour
{
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
	private static void Install()
	{
		GameObject go = new GameObject("DojoFreezeProbe");
		DontDestroyOnLoad(go);
		go.AddComponent<DojoFreezeProbe>();
	}

	private void Start()
	{
		Application.logMessageReceived += (msg, stack, type) =>
		{
			if (type == LogType.Exception)
			{
				Debug.LogError("[FREEZEPROBE] UNCAUGHT: " + msg + "\n" + stack);
			}
		};
		StartCoroutine(Run());
	}

	private IEnumerator Run()
	{
		Main main = null;
		float waited = 0f;
		while (waited < 60f)
		{
			main = UnityEngine.Object.FindObjectOfType<Main>();
			if (main != null && main.battleController != null && main.player != null
				&& main.resourceCollection != null)
			{
				break;
			}
			yield return new WaitForSeconds(0.5f);
			waited += 0.5f;
		}
		if (main == null || main.battleController == null)
		{
			Debug.LogError("[FREEZEPROBE] Main never became ready");
			yield break;
		}
		yield return new WaitForSeconds(3f);

		// Stage cost: Crater costs 1 x ResourceType 7 per fight.
		main.resourceCollection.UpdateResourceQuantity((ResourceType)7, 100f);
		Debug.Log("[FREEZEPROBE] granted stage cost; balance=" + main.resourceCollection[(ResourceType)7]);

		// Control: can a bare, fresh ItemWithQuantity (itemData null) serialize at
		// all on this scripting backend? If this fails, the bug is type-level
		// (JobData: [Serializable] but base ScriptableObject is not) and ANY
		// battle result containing a drop can never be saved.
		Debug.Log("[FREEZEPROBE] CONTROL bare ItemWithQuantity: " + TrySerialize(new ItemWithQuantity((ResourceType)3, 1f)));
		Debug.Log("[FREEZEPROBE] CONTROL List<ItemWithQuantity> w/ 1 element: " + TrySerialize(new List<ItemWithQuantity> { new ItemWithQuantity((ResourceType)3, 1f) }));
		Debug.Log("[FREEZEPROBE] CONTROL empty List<ItemWithQuantity>: " + TrySerialize(new List<ItemWithQuantity>()));
		try
		{
			using (MemoryStream ms = new MemoryStream())
			{
				BinaryFormatter bf = new BinaryFormatter();
				bf.Serialize(ms, new ItemWithQuantity((ResourceType)52, 2.5f));
				ms.Position = 0L;
				ItemWithQuantity back = (ItemWithQuantity)bf.Deserialize(ms);
				Debug.Log("[FREEZEPROBE] CONTROL round-trip: item=" + back.item + " qty=" + back.quantity
					+ ((back.item == (ResourceType)52 && back.quantity == 2.5f) ? " CORRECT" : " WRONG"));
			}
		}
		catch (Exception e)
		{
			Debug.LogError("[FREEZEPROBE] CONTROL round-trip FAILED: " + e.GetType().Name + ": " + e.Message);
		}

		Audit(main, "baseline (before any battle)");

		// Reported sequence: wall, wall -> boss appears -> dingo, then the wall
		// fight after the boss is the one that freezes. Run one extra for margin.
		string[] labels = { "battle1 Crater Wall", "battle2 Crater Wall", "battle3 BOSS Aggressive Dingo", "battle4 Crater Wall AFTER BOSS", "battle5 Crater Wall" };
		for (int i = 0; i < labels.Length; i++)
		{
			yield return RunOneBattle(main, labels[i]);
		}
		Debug.Log("[FREEZEPROBE] DONE.");
	}

	private IEnumerator RunOneBattle(Main main, string label)
	{
		Debug.Log("[FREEZEPROBE] ---- starting " + label);
		try
		{
			main.OnStageSelect("Crater");
		}
		catch (Exception e)
		{
			Debug.LogError("[FREEZEPROBE] OnStageSelect threw: " + e);
			yield break;
		}

		// Wait for the animator transition to hand the battle over.
		float t = 0f;
		while (t < 25f)
		{
			var b = main.battleController.GetCurrentBattle();
			if (b != null && !b.BattleComplete)
			{
				break;
			}
			yield return new WaitForSeconds(0.25f);
			t += 0.25f;
		}
		var battle = main.battleController.GetCurrentBattle();
		if (battle == null || battle.BattleComplete)
		{
			Debug.LogError("[FREEZEPROBE] " + label + ": battle never started (transition stuck?) after " + t + "s");
			Audit(main, label + " [stuck-state]");
			yield break;
		}
		Debug.Log("[FREEZEPROBE] " + label + ": battle started (opponent=" + battle.GetOpponent().Name + ")");

		Audit(main, label + " [mid-battle]");

		// Let it run a few real seconds (opponent lands an action), poke a skill.
		yield return new WaitForSeconds(2f);
		try
		{
			BattlePlayer bp = battle.GetPlayer() as BattlePlayer;
			if (bp != null)
			{
				bp.UseSkill(0);
			}
		}
		catch (Exception e)
		{
			Debug.LogError("[FREEZEPROBE] UseSkill threw: " + e);
		}
		yield return new WaitForSeconds(2f);

		try
		{
			main.WinCombat();
		}
		catch (Exception e)
		{
			Debug.LogError("[FREEZEPROBE] WinCombat threw: " + e);
		}

		// Battle completes on the next sim ticks; the battle-end SaveState fires
		// inside that same FixedUpdate (uncaught exceptions surface in the log).
		t = 0f;
		while (t < 10f)
		{
			var b = main.battleController.GetCurrentBattle();
			if (b == null || b.BattleComplete)
			{
				break;
			}
			yield return new WaitForSeconds(0.25f);
			t += 0.25f;
		}
		yield return new WaitForSeconds(2.5f);
		Audit(main, label + " [after win]");
		// Let the end overlay finish before the next OnStageSelect.
		yield return new WaitForSeconds(2f);
	}

	// ---- the save-graph audit ------------------------------------------------

	private static string TrySerialize(object o)
	{
		if (o == null)
		{
			return "null-skip";
		}
		try
		{
			using (MemoryStream ms = new MemoryStream())
			{
				new BinaryFormatter().Serialize(ms, o);
				return "OK " + ms.Length + "b";
			}
		}
		catch (Exception e)
		{
			return "FAIL " + e.GetType().Name + ": " + e.Message;
		}
	}

	// Serialize each piece of the graph separately; the formatter itself is the
	// detector, so no reflection blind spots. Drill into the Crater stage's
	// lastBattleResult explicitly (that's where the poison correlates).
	private void Bisect(Main main, MainSaveState s, string label)
	{
		Debug.Log("[FREEZEPROBE] BISECT " + label + " logUnlocks: " + TrySerialize(s.logUnlocks));
		Debug.Log("[FREEZEPROBE] BISECT " + label + " playerResourceSaveData: " + TrySerialize(s.playerResourceSaveData));
		Debug.Log("[FREEZEPROBE] BISECT " + label + " jobSaveData: " + TrySerialize(s.jobSaveData));
		Debug.Log("[FREEZEPROBE] BISECT " + label + " researchSaveData: " + TrySerialize(s.researchSaveData));
		Debug.Log("[FREEZEPROBE] BISECT " + label + " eventUnlockSaveData: " + TrySerialize(s.eventUnlockSaveData));
		PlayerSaveData p = s.playerSaveData;
		Debug.Log("[FREEZEPROBE] BISECT " + label + " playerSaveData: " + TrySerialize(p));
		if (p != null)
		{
			Debug.Log("[FREEZEPROBE] BISECT " + label + " .skills: " + TrySerialize(p.SkillsSaveData));
			Debug.Log("[FREEZEPROBE] BISECT " + label + " .stats: " + TrySerialize(p.StatSaveData));
			Debug.Log("[FREEZEPROBE] BISECT " + label + " .stageProgress: " + TrySerialize(p.StageProgressSaveData));
			if (p.StageProgressSaveData != null)
			{
				foreach (PlayerStageProgressItem item in p.StageProgressSaveData.StageProgress)
				{
					string r = TrySerialize(item);
					if (r.StartsWith("FAIL") || item.StageName == "Crater")
					{
						Debug.Log("[FREEZEPROBE] BISECT " + label + " stage '" + item.StageName + "': " + r);
						DumpStageItem(item, label);
					}
				}
			}
		}
	}

	private void DumpStageItem(PlayerStageProgressItem item, string label)
	{
		Debug.Log("[FREEZEPROBE] DUMP stage=" + item.StageName + " completions=" + item.Completions
			+ " boss=" + item.CurrentBossEncounterState + " seen=" + string.Join("|", item.SeenOpponents.ToArray())
			+ " seenList: " + TrySerialize(item.SeenOpponents));
		BattleResult br = item.LastBattleResult;
		if (br == null)
		{
			Debug.Log("[FREEZEPROBE] DUMP lastBattleResult=null");
			return;
		}
		Debug.Log("[FREEZEPROBE] DUMP lastBattleResult type=" + br.GetType().FullName
			+ " opponent=" + br.OpponentName + " won=" + br.PlayerWon + " isBoss=" + br.IsBoss
			+ " whole: " + TrySerialize(br));
		Debug.Log("[FREEZEPROBE] DUMP skillUsages: " + TrySerialize(br.SkillUsages));
		DumpItemList("drops", br.Drops, label);
		DumpItemList("consumedAmmo", br.ConsumedAmmo, label);
		DumpItemList("ammoPool", br.AmmoPool, label);
	}

	private void DumpItemList(string name, List<ItemWithQuantity> list, string label)
	{
		if (list == null)
		{
			Debug.Log("[FREEZEPROBE] DUMP " + name + "=null");
			return;
		}
		Debug.Log("[FREEZEPROBE] DUMP " + name + " count=" + list.Count + " listType=" + list.GetType().FullName
			+ " whole: " + TrySerialize(list));
		for (int i = 0; i < list.Count; i++)
		{
			ItemWithQuantity iw = list[i];
			if (iw == null)
			{
				Debug.Log("[FREEZEPROBE] DUMP " + name + "[" + i + "] = null entry");
				continue;
			}
			Debug.Log("[FREEZEPROBE] DUMP " + name + "[" + i + "] runtimeType=" + iw.GetType().FullName
				+ " item=" + iw.item + " qty=" + iw.quantity
				+ " itemData=" + (object.ReferenceEquals(iw.itemData, null) ? "null" : (iw.itemData.GetType().FullName + " '" + iw.itemData.name + "'"))
				+ " element: " + TrySerialize(iw));
		}
	}

	private void Audit(Main main, string label)
	{
		MainSaveState s;
		try
		{
			var jobs = (Dictionary<ResourceType, Job>)PrivateField(main, "jobsByResource");
			var research = (List<ResearchTopic>)PrivateField(main, "researchTopics");
			var events = (List<EventUnlock>)PrivateField(main, "eventUnlocks");
			s = new MainSaveState(main.resourceCollection, jobs, research, Main.assignedWorkers,
				events, main.player.SaveData, main.pausedDateTime, main.playerActiveTime,
				main.playerTotalTime, Main.userId, Main.GAME_VERSION,
				main.logController.GetLogUnlockList(), Main.speedBoostTimer, Main.speedBoostRechargeTimer);
		}
		catch (Exception e)
		{
			Debug.LogError("[FREEZEPROBE] AUDIT " + label + ": building MainSaveState threw: " + e);
			return;
		}

		List<string> hits = new List<string>();
		try
		{
			Walk(s, "save", new HashSet<object>(ReferenceComparer.Instance), 0, hits);
		}
		catch (Exception e)
		{
			Debug.LogError("[FREEZEPROBE] AUDIT " + label + ": walker threw: " + e);
		}
		if (hits.Count == 0)
		{
			Debug.Log("[FREEZEPROBE] AUDIT " + label + ": graph clean (no UnityEngine.Object reachable)");
		}
		else
		{
			foreach (string h in hits)
			{
				Debug.LogError("[FREEZEPROBE] AUDIT " + label + ": POISON " + h);
			}
		}

		try
		{
			using (MemoryStream ms = new MemoryStream())
			{
				new BinaryFormatter().Serialize(ms, s);
				Debug.Log("[FREEZEPROBE] AUDIT " + label + ": test-serialize OK (" + ms.Length + " bytes)");
			}
		}
		catch (Exception e)
		{
			Debug.LogError("[FREEZEPROBE] AUDIT " + label + ": TEST-SERIALIZE FAILED: " + e.GetType().Name + ": " + e.Message);
			try
			{
				Bisect(main, s, label);
			}
			catch (Exception e2)
			{
				Debug.LogError("[FREEZEPROBE] BISECT threw: " + e2);
			}
		}
	}

	private static object PrivateField(object o, string name)
	{
		FieldInfo fi = o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		if (fi == null)
		{
			throw new Exception("field not found: " + name);
		}
		return fi.GetValue(o);
	}

	private void Walk(object node, string path, HashSet<object> seen, int depth, List<string> hits)
	{
		if (node == null || depth > 16 || hits.Count > 40)
		{
			return;
		}
		Type t = node.GetType();
		if (t.IsPrimitive || node is string || t.IsEnum || node is DateTime || node is decimal)
		{
			return;
		}
		UnityEngine.Object uo = node as UnityEngine.Object;
		if (uo != null)
		{
			hits.Add(path + "  ==>  " + t.FullName + " '" + uo.name + "'");
			return;
		}
		if (!t.IsValueType)
		{
			if (seen.Contains(node))
			{
				return;
			}
			seen.Add(node);
		}
		System.Collections.IDictionary dict = node as System.Collections.IDictionary;
		if (dict != null)
		{
			int i = 0;
			foreach (System.Collections.DictionaryEntry entry in dict)
			{
				Walk(entry.Key, path + ".key[" + i + "]", seen, depth + 1, hits);
				Walk(entry.Value, path + ".val[" + i + "]", seen, depth + 1, hits);
				i++;
			}
			return;
		}
		System.Collections.IEnumerable en = node as System.Collections.IEnumerable;
		if (en != null)
		{
			int i = 0;
			foreach (object item in en)
			{
				Walk(item, path + "[" + i + "]", seen, depth + 1, hits);
				i++;
			}
			return;
		}
		for (Type ct = t; ct != null && ct != typeof(object); ct = ct.BaseType)
		{
			FieldInfo[] fields = ct.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
			foreach (FieldInfo fi in fields)
			{
				object v;
				try
				{
					v = fi.GetValue(node);
				}
				catch (Exception)
				{
					continue;
				}
				Walk(v, path + "." + fi.Name, seen, depth + 1, hits);
			}
		}
	}

	private class ReferenceComparer : IEqualityComparer<object>
	{
		public static readonly ReferenceComparer Instance = new ReferenceComparer();

		public new bool Equals(object a, object b)
		{
			return ReferenceEquals(a, b);
		}

		public int GetHashCode(object o)
		{
			return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
		}
	}
}
