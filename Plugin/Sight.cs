using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NPC;
using UnityEngine;

namespace AutoConsumeMod
{
	/// <summary>
	/// Who could see the player right now, by the game's own rules (NPC_FOV and SurveilanceCamera) but without rolling
	/// dice or firing any of the game's events: Witness.IsWitnessed would report a crime to the witness.
	/// </summary>
	internal static class Sight
	{
		internal struct Result
		{
			public bool Seen;       // at least one person or camera has a line of sight
			public bool Camera;     // one of them is a camera
			public int Watchers;
			public float Chance;    // the highest chance (0-1) that one of them notices you
		}

		private static readonly FieldInfo cacheField = AccessTools.Field(typeof(Witness), "cache");
		private static readonly FieldInfo fovField = AccessTools.Field(typeof(Witness), "fov");
		private static readonly FieldInfo camField = AccessTools.Field(typeof(Witness), "surveilanceCamera");
		private static readonly FieldInfo camOffsetField = AccessTools.Field(typeof(SurveilanceCamera), "offset");
		private static readonly Dictionary<Witness, KeyValuePair<NPC_FOV, SurveilanceCamera>> parts = new Dictionary<Witness, KeyValuePair<NPC_FOV, SurveilanceCamera>>();
		private static readonly Dictionary<NPC_FOV, NPCInfo> infos = new Dictionary<NPC_FOV, NPCInfo>();

		internal static void ClearCaches() { parts.Clear(); infos.Clear(); }

		internal static Result Check(bool npcs, bool cameras, bool crimeOnly)
		{
			var r = new Result();
			var list = cacheField != null ? cacheField.GetValue(null) as List<Witness> : null;
			if (list == null || PlayerLocator.instance == null) return r;
			Vector3 target = PlayerLocator.instance.playerHeadPosition - Vector3.up * 0.25f;
			for (int i = 0; i < list.Count; i++)
			{
				Witness w = list[i];
				if (w == null || !w.enabled || !w.gameObject.activeInHierarchy) continue;
				if (crimeOnly && w.dontDetectCrimes) continue;
				KeyValuePair<NPC_FOV, SurveilanceCamera> p;
				if (!parts.TryGetValue(w, out p))
				{
					p = new KeyValuePair<NPC_FOV, SurveilanceCamera>(fovField != null ? fovField.GetValue(w) as NPC_FOV : null, camField != null ? camField.GetValue(w) as SurveilanceCamera : null);
					if (p.Key == null && p.Value == null) { p = new KeyValuePair<NPC_FOV, SurveilanceCamera>(w.GetComponent<NPC_FOV>(), w.GetComponent<SurveilanceCamera>()); }
					parts[w] = p;
				}
				float chance = 0f; bool isCam = false;
				try
				{
					if (p.Key != null) { if (!npcs) continue; chance = NpcChance(w, p.Key, target); }
					else if (p.Value != null) { if (!cameras) continue; chance = CameraChance(w, p.Value, target); isCam = chance >= 0f; }
				}
				catch (Exception) { continue; }
				if (chance < 0f) continue;   // cannot see you
				r.Seen = true; r.Watchers++;
				if (isCam) r.Camera = true;
				if (chance > r.Chance) r.Chance = chance;
			}
			return r;
		}

		// -1 = cannot see you, otherwise the chance that the game's witness roll succeeds (NPC_FOV.CheckIfTargetIsDetected x Witness.propability).
		private static float NpcChance(Witness w, NPC_FOV fov, Vector3 target)
		{
			NPCInfo info;
			if (!infos.TryGetValue(fov, out info)) infos[fov] = info = fov.GetComponent<NPCInfo>();
			if (info != null && info.Sleeping()) return -1f;
			if (fov.headPosition == null) return -1f;
			Vector3 eyePos = fov.headPosition.TransformPoint(Vector3.zero + fov.offset);
			Vector3 to = target - eyePos;
			float dist = to.magnitude;
			if (dist > fov.maxDistance) return -1f;
			float angle = Vector3.Angle(fov.headPosition.TransformDirection(fov.axis), to);
			if (angle > fov.FOV) return -1f;
			RaycastHit hit;
			if (NPCManager.instance == null || !Physics.Raycast(eyePos, to, out hit, fov.maxDistance, NPCManager.instance.fovMasks)) return -1f;
			bool beyond = Vector3.Distance(eyePos, hit.point) > dist;
			if (!(beyond || hit.collider.GetComponentInParent<PlayerLocator>() != null)) return -1f;
			return Mathf.Clamp01(w.propability * Mathf.Lerp(fov.detectionPropabilityFocus, fov.detectionPropabilityEdge, angle / fov.FOV));
		}

		private static float CameraChance(Witness w, SurveilanceCamera cam, Vector3 target)
		{
			if (!cam.active) return -1f;
			Vector3 offset = camOffsetField != null ? (Vector3)camOffsetField.GetValue(cam) : Vector3.zero;
			Transform t = cam.transform;
			Vector3 eyePos = t.TransformPoint(t.localPosition + offset);
			Vector3 to = target - eyePos;
			float dist = to.magnitude;
			if (dist > cam.range) return -1f;
			if (Vector3.Angle(t.TransformDirection(cam.direction), to) > cam.FOV) return -1f;
			RaycastHit hit;
			if (!Physics.Raycast(eyePos, to, out hit, cam.range)) return -1f;
			bool beyond = Vector3.Distance(eyePos, hit.point) > dist;
			if (!(beyond || hit.collider.GetComponentInParent<PlayerLocator>() != null)) return -1f;
			return Mathf.Clamp01(w.propability);
		}
	}
}
