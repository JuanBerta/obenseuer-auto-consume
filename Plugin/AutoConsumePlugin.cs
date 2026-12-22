using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.Mono;
using BepInEx.Unity.Mono.Configuration;
using HarmonyLib;
using OS.Items;
using UnityEngine;

[assembly: AssemblyTitle("Obenseuer-AutoConsume")]
[assembly: AssemblyDescription("Uses food, drinks, cigarettes, hygiene items and a bottle for you when a need passes its limit.")]
[assembly: AssemblyCompany("JuanBerta")]
[assembly: AssemblyProduct("Obenseuer Auto Consume")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

namespace AutoConsumeMod
{
	public enum PickMode
	{
		SoonestToSpoil,
		Happiest,
		Unhappiest,
		Cheapest,
		LowestQuality,
		KeepLevel
	}

	public enum ExpectGoal
	{
		Off,
		Raise,
		Lower
	}

	/// <summary>
	/// Auto Consume: when a need passes the limit you set, use the best matching item from the inventory or backpack,
	/// the way you would by clicking it. Which item is "best" is a setting you can change in the inventory screen:
	/// the one that spoils first, the one that makes you happiest, or the one that makes you feel worst.
	/// Items that hurt (take health, cause bleeding) are only used while the inventory also holds something that heals.
	/// </summary>
	[BepInPlugin("JuanBerta.Obenseuer.AutoConsume", "Auto Consume", "1.5.0")]
	public class AutoConsumePlugin : BaseUnityPlugin
	{
		internal sealed class Need
		{
			public string Id, Label;
			public ConfigEntry<bool> On;
			public ConfigEntry<float> Limit;
			public bool Craving;                         // true: the need is bad when the value is HIGH (cravings); false: bad when it is LOW, like the HUD bars
			public Func<PlayerStats, float> Value;       // the number shown in the game's HUD for it
		}

		internal static ConfigEntry<bool> NoOverfill, AutoOn, HarmfulIfHealing, UseStolen, StolenUnwitnessed, Notify, ShowPanel, UseBank;
		internal static ConfigEntry<KeyboardShortcut> Hotkey;
		internal static ConfigEntry<PickMode> Mode;
		internal static ConfigEntry<bool> Variety;
		internal static ConfigEntry<float> VarietyStrength;
		private static BepInEx.Logging.ManualLogSource log;
		internal static void Warn(string text) { if (log != null) log.LogWarning(text); }
		internal static ConfigEntry<ExpectGoal> Goal;
		internal static ConfigEntry<bool> GoalExtra;
		internal static ConfigEntry<float> GoalExtraBelow;
		internal static ConfigEntry<float> Interval;
		internal static readonly List<Need> Needs = new List<Need>();
		internal static AutoConsumePlugin Instance;

		private float nextCheck;
		private bool burst;
		private float nextBurst;
		private Func<SlotController, ItemData> slotItemData;

		private void Awake()
		{
			log = Logger;
			Instance = this;
			AutoOn = Config.Bind("General", "AutoConsume", true, "Check your needs on its own every few seconds. Off = only the hotkey uses items.");
			Hotkey = Config.Bind("General", "Hotkey", new KeyboardShortcut(KeyCode.F9, KeyCode.LeftShift), "Check your needs right now and keep going until every need over its limit is served (or nothing suitable is left).");
			Mode = Config.Bind("General", "Pick", PickMode.SoonestToSpoil, "Which suitable item is used first. SoonestToSpoil, Happiest (the one that lifts your mood most), Unhappiest (the one that makes you feel worst) or KeepLevel (keeps your expectation level where it is, and uses items that lower it only when there is nothing else). Also changeable in the inventory screen.");
			Goal = Config.Bind("Expectations", "Goal", ExpectGoal.Off, "Off = no goal. Raise = use the items that push your expectation level up the most (the nicest food, drink and things) until it is at its maximum (the MAX_EXPECTATIONS achievement). Lower = use the ones that push it down the most (the worst ones) until it is at its minimum (MIN_EXPECTATIONS). Overrides Pick while the goal is not reached. Also changeable in the inventory screen.");
			GoalExtra = Config.Bind("Expectations", "UseExtraItems", true, "While a goal is set and not reached, also use goal items when a bar has room, not only at its limit (see TopUpBelow). Each item only moves the expectation level a little, so this is what makes the goal reachable. Off = the goal only changes which item is picked.");
			GoalExtraBelow = Config.Bind("Expectations", "TopUpBelow", 85f, new ConfigDescription("With a goal set, satiety, hydration, rest and cleanliness are topped up whenever they are at or below this value (never past 100 if NeverOverfillNeeds is on).", new AcceptableValueRange<float>(0f, 100f)));
			Interval = Config.Bind("General", "CheckEverySeconds", 2f, new ConfigDescription("How often the automatic check runs.", new AcceptableValueRange<float>(0.5f, 30f)));
			HarmfulIfHealing = Config.Bind("Safety", "HarmfulIfHealingAvailable", true, "Items that take health or cause bleeding are only used when the inventory or backpack also holds an item that gives health. Off = they are never used.");
			UseStolen = Config.Bind("Safety", "UseStolenItems", true, "Use items that belong to somebody else (stolen goods in your inventory or backpack). Off = they are never used.");
			StolenUnwitnessed = Config.Bind("Safety", "StolenOnlyWhenUnwitnessed", true, "Using stolen goods in front of a witness is a crime, so stolen items are only used while nobody can see you. Off = they are used even when seen.");
			Variety = Config.Bind("Variety", "FoodVariety", true, "Eating or drinking something makes the game's \"used recently\" mood penalty wear off your other foods and drinks, so variety brings the mood back faster. Applies to things consumed by hand too.");
			VarietyStrength = Config.Bind("Variety", "Strength", 0.5f, new ConfigDescription("How much the other foods and drinks recover each time. 1 = as much as it adds to the one consumed, 0.5 = half of that.", new AcceptableValueRange<float>(0f, 2f)));
			try { Harmony.CreateAndPatchAll(typeof(FoodVariety)); } catch (Exception e) { Logger.LogWarning("Food variety patch: " + e.Message); }
			UseBank = Config.Bind("Bank", "UseBankInventory", true, "When nothing suitable is in your inventory or backpack, take one item from the Bank Inventory mod's bank and use it. Needs the Bank Inventory mod; does nothing without it. Your own items are always used first.");
			NoOverfill = Config.Bind("Safety", "NeverOverfillNeeds", true, "Never use an item that would push a need bar over 100 (satiety, hydration, rest or cleanliness): eating or drinking past 100 fills your bladder and bowels instead. Off = the item may waste part of its effect.");
			PreferEnergy = Config.Bind("Energy", "PreferEnergyFoodAndDrinks", true, "When your rest bar is at or below PreferEnergyBelow, food and drinks that also give rest (coffee, energy drinks...) are picked first for hunger and thirst, the most rest first.");
			PreferEnergyBelow = Config.Bind("Energy", "PreferEnergyBelow", 70f, new ConfigDescription("Rest bar (as in the HUD) at or below which energy food and drinks are preferred.", new AcceptableValueRange<float>(0f, 100f)));
			StayAwake = Config.Bind("Energy", "StayAwake", true, "Postpone sleep: when the rest bar drops to StayAwakeBelow, use something that gives rest even if the Rest need is switched off or it would overfill the bar, so you do not pass out. Looks in the inventory, the backpack and the bank.");
			StayAwakeBelow = Config.Bind("Energy", "StayAwakeBelow", 8f, new ConfigDescription("Rest bar at or below which StayAwake steps in (you pass out when it reaches 0).", new AcceptableValueRange<float>(0f, 50f)));
			NeverUse = Config.Bind("Lists", "NeverUse", "", "Item names that are never used, separated by ; (for example: Rich Whiskey;Gold Duck). Names as shown in the game, any case.");
			UseFirst = Config.Bind("Lists", "UseFirst", "", "Item names that are used before anything else that fits, separated by ;.");
			RadiationAlcohol = Config.Bind("Radiation", "UseAlcoholForRadiation", true, "The drinks that clear radiation in this game are strong alcohol (vodka, moonshine, whiskey...). On = the Radiation need may use them, but only while your blood alcohol is below RadiationMaxAlcohol.");
			RadiationMaxAlcohol = Config.Bind("Radiation", "RadiationMaxAlcohol", 50f, new ConfigDescription("Blood alcohol (0-100, you pass out above 100) at or above which no alcohol is used for radiation.", new AcceptableValueRange<float>(0f, 95f)));
			Notify = Config.Bind("General", "Notifications", true, "Show a notification for each item used.");
			ShowPanel = Config.Bind("General", "InventoryPanel", true, "Show the Auto Consume settings panel while the inventory is open.");

			// The numbers match the HUD bars (higher = better), so "limit 50" means "when the bar drops to 50".
			AddNeed("Bleeding", "Bleeding (bandages)", 10f, true, st => st.health.Bleeding, false);
			AddNeed("Health", "Health (healing items)", 50f, false, st => st.health.currentStatus, false);
			AddNeed("Hunger", "Satiety (food)", 50f, false, st => 100f - st.hungerAndThirst.Hunger);
			AddNeed("Thirst", "Hydration (drinks)", 50f, false, st => 100f - st.hungerAndThirst.Thirst);
			AddNeed("Tiredness", "Rest (coffee and the like)", 25f, false, st => 100f - st.tiredness.currentStatus);
			AddNeed("Hygiene", "Cleanliness (hygiene items)", 50f, false, st => st.hygiene.Hygiene);
			AddNeed("Mood", "Mood (depression, nice items)", 70f, true, st => st.mentalHealth.currentStatus, false);
			AddNeed("Radiation", "Radiation dose (anti-radiation drinks)", 60f, true, st => Mathf.Clamp(st.radiation.Dose / Mathf.Max(1f, st.radiation.DoseDamageThreshold) * 100f, 0f, 100f), false);
			AddNeed("Bladder", "Toilet reserve (into a bottle)", 15f, false, st => 100f - st.hungerAndThirst.Bladder);
			AddNeed("Alcohol", "Alcohol craving", 90f, true, st => st.addictions.AlcoholNeed);
			AddNeed("Smoking", "Smoking craving", 90f, true, st => st.addictions.SmokingNeed);
			AddNeed("Mushrooms", "Mushroom craving", 90f, true, st => st.addictions.MushroomNeed);

			MethodInfo m = AccessTools.Method(typeof(Inventory), "GetSlotItemData");
			if (m != null) slotItemData = (Func<SlotController, ItemData>)Delegate.CreateDelegate(typeof(Func<SlotController, ItemData>), m);
			else Logger.LogWarning("Inventory.GetSlotItemData not found: items cannot be listed.");
			Logger.LogInfo("Auto Consume loaded.");
		}

		private void AddNeed(string id, string label, float limit, bool craving, Func<PlayerStats, float> value, bool on = true)
		{
			var n = new Need { Id = id, Label = label, Craving = craving, Value = value };
			n.On = Config.Bind("Needs", id + "Enabled", on, "Serve this need automatically.");
			string d = craving ? "Use something when the craving reaches this value (0-100)." : "Use something when the bar shown in the HUD drops to this value or below (0-100).";
			n.Limit = Config.Bind("Needs", id + (craving ? "UseAbove" : "UseBelow"), limit, new ConfigDescription(d, new AcceptableValueRange<float>(0f, 100f)));
			Needs.Add(n);
		}

		// ---- when to run -------------------------------------------------------------------------------------------

		private bool CanRun()
		{
			try
			{
				if (PlayerStats.instance == null || Inventory.instance == null || ItemInfo.instance == null) return false;
				if (PlayerStats.instance.StatsProgressDisabled || Time.timeScale <= 0f) return false;
				if (WaitingController.instance != null && WaitingController.instance.IsSleeping) return false;
				if (GameUIController.instance != null && GameUIController.instance.IsAnyMenuOpen()) return false;
				if (PlayerCameraAnimations.ItemAnimationPlaying) return false;
				return true;
			}
			catch (Exception) { return false; }
		}

		private void Update()
		{
			if (Hotkey.Value.IsDown()) { burst = true; nextBurst = 0f; }
			if (burst)
			{
				if (Time.unscaledTime < nextBurst || !CanRun()) return;
				nextBurst = Time.unscaledTime + 0.8f;
				if (!RunOnce()) { burst = false; LogStatus(); }
				return;
			}
			if (!AutoOn.Value || Time.unscaledTime < nextCheck) return;
			nextCheck = Time.unscaledTime + Interval.Value;
			if (!CanRun()) return;
			RunOnce();
		}

		// ---- one check ---------------------------------------------------------------------------------------------

		internal static ConfigEntry<bool> PreferEnergy, StayAwake, RadiationAlcohol;
		internal static ConfigEntry<string> NeverUse, UseFirst;
		internal static ConfigEntry<float> RadiationMaxAlcohol;
		internal static ConfigEntry<float> PreferEnergyBelow, StayAwakeBelow;
		private static bool exhausted;     // StayAwake is stepping in this check
		private static string picking;     // the need being picked for (Better uses it)

		private static float RestBar(PlayerStats ps) { return 100f - ps.tiredness.currentStatus; }

		private sealed class Cand
		{
			public ItemData Data;
			public ItemConsumable Consumable;
			public Item Used;
			public float Left;      // hours until it spoils (bigger = lasts)
			public float Mental;    // game's mood number: lower = happier
			public int Value;
			public bool First;      // on the UseFirst list
			public float Quality = 1f;
		}

		private static bool InList(ConfigEntry<string> list, Item a, Item b)
		{
			string t = list.Value;
			if (string.IsNullOrEmpty(t)) return false;
			foreach (string part in t.Split(';'))
			{
				string n = part.Trim();
				if (n.Length == 0) continue;
				if ((a != null && string.Equals(a.Title, n, StringComparison.OrdinalIgnoreCase)) || (b != null && string.Equals(b.Title, n, StringComparison.OrdinalIgnoreCase))) return true;
			}
			return false;
		}

		private static float QualityOf(object[] meta)
		{
			try { ItemQualityData q = meta != null ? ItemMetaUtilities.GetMetaOfType<ItemQualityData>(meta) : null; return q != null ? q.quality : 1f; }
			catch (Exception) { return 1f; }
		}

		/// <summary>Uses one item (or relieves the bladder). False when nothing was needed or nothing suitable exists.</summary>
		private bool RunOnce()
		{
			try
			{
				PlayerStats ps = PlayerStats.instance;
				List<ItemData> items = null;
				bool? healing = null;
				exhausted = StayAwake.Value && RestBar(ps) <= StayAwakeBelow.Value;
				foreach (Need n in Needs)
				{
					if (!n.On.Value && !(exhausted && n.Id == "Tiredness")) continue;
					if (!Triggered(n, ps)) continue;
					if (n.Id == "Bladder") { if (RelieveBladder()) return true; continue; }
					if (items == null) items = ListItems();
					if (healing == null) healing = HealingAvailable(items);
					Cand best = FindBest(items, n, healing.Value);
					// Order: inventory, then backpack (both in ListItems; backpack slots without a UI object are fetched), then the bank (only for a real need, never for a top-up).
					if (best == null && AtLimit(n, ps) && FetchFromBackpack(n, healing.Value))
					{
						try { Inventory.instance.UpdateAllSlots(); } catch (Exception) { }
						items = ListItems();
						best = FindBest(items, n, healing.Value);
						if (best == null) return true;
					}
					if (best == null && UseBank.Value && AtLimit(n, ps) && FetchFromBank(n, healing.Value))
					{
						try { Inventory.instance.UpdateAllSlots(); } catch (Exception) { }
						items = ListItems();
						best = FindBest(items, n, healing.Value);
						if (best == null) return true;   // it is in the inventory now; the next check picks it up
					}
					// Keep level does the same when the item at hand would lower the expectation level and a happier one is stored away.
					// Happiest / Raise: do not use the item at hand when a happier one waits in the backpack or the bank. Fetch that one
					// into the inventory instead (the next check uses it). Only for a real need, like the other fetches.
					if (best != null && AtLimit(n, ps) && (WantsHappiest() || (Keeping() && Lowers(best))))
					{
						bool fetched = FetchFrom(PackOrNull(), packCooldown, "the backpack", n, healing.Value, best)
							|| (UseBank.Value && FetchFrom(BankOrNull(), bankCooldown, "the bank", n, healing.Value, best));
						if (fetched)
						{
							try { Inventory.instance.UpdateAllSlots(); } catch (Exception) { }
							return true;
						}
					}
					if (best == null) continue;
					// A top-up before the real limit is only worth it when this item moves the expectation level the way the goal wants.
					if (!AtLimit(n, ps) && !Pulls(best)) continue;
					// Mood items are not consumed just to drift back to the neutral 50: only when their own target is above it.
					if (n.Id == "Mood" && !AtLimit(n, ps) && !LiftsAboveNeutral(best)) continue;
					Use(best, n);
					return true;
				}
			}
			catch (Exception e) { Logger.LogWarning("Auto Consume: " + e.Message); }
			return false;
		}

		internal static bool Triggered(Need n, PlayerStats ps)
		{
			if (exhausted && n.Id == "Tiredness") return true;
			float v = n.Value(ps);
			// Raise: nice "mood" items also count while you feel fine, otherwise the Mood need only fires when you are
			// depressed. RunOnce still checks that the item really pulls the expectation level up.
			if (n.Id == "Mood" && GoalActive() && GoalExtra.Value && Goal.Value == ExpectGoal.Raise) return true;
			if (n.Craving) return v >= n.Limit.Value;
			float limit = n.Limit.Value;
			if (GoalActive() && GoalExtra.Value && n.Id != "Bladder") limit = Math.Max(limit, GoalExtraBelow.Value);
			return v <= limit;
		}

		private static bool AtLimit(Need n, PlayerStats ps)
		{
			if (exhausted && n.Id == "Tiredness") return true;
			float v = n.Value(ps);
			return n.Craving ? v >= n.Limit.Value : v <= n.Limit.Value;
		}

		/// <summary>Where one use of this item would pull the expectation level (the game's CalculateNewExpectationLevel), true if that is toward the goal.</summary>
		private static bool Pulls(Cand c)
		{
			try
			{
				if (!GoalActive()) return false;
				float raw = c.Mental - PlayerStatsMentalHealth.expectationOffset;
				float target = Mathf.Clamp(50f - raw / 1.5f * 50f, 0f, 100f);
				float now = ExpectationNow();
				return Goal.Value == ExpectGoal.Raise ? target > now + 0.05f : target < now - 0.05f;
			}
			catch (Exception) { return false; }
		}

		/// <summary>The item itself is still nice: its mood number without your expectation offset is below zero. An item you
		/// have used too often is neutral (zero) and only pulls toward 50.</summary>
		private static bool LiftsAboveNeutral(Cand c)
		{
			try { return c.Mental - PlayerStatsMentalHealth.expectationOffset < -0.015f; }
			catch (Exception) { return false; }
		}

		/// <summary>True when the Keep level pick decides. An Expectations goal that is not reached yet wins over it.</summary>
		private static bool Keeping()
		{
			return Mode.Value == PickMode.KeepLevel && !GoalActive();
		}

		/// <summary>True while the pick should lean on mood: Happiest mode, or the Expectations goal Raise.</summary>
		private static bool WantsHappiest()
		{
			// Keep level may use any item as a last resort, so nothing is ruled out, even after a Raise goal is reached.
			if (Keeping()) return false;
			// The Lower goal needs the unhappy items, so it wins over a Happiest pick setting until it is reached.
			if (Goal.Value == ExpectGoal.Lower && !GoalReached()) return false;
			return Mode.Value == PickMode.Happiest || Goal.Value == ExpectGoal.Raise;
		}

		/// <summary>One use of this item would pull the expectation level down (the game's CalculateNewExpectationLevel).</summary>
		private static bool Lowers(Cand c)
		{
			try
			{
				float raw = c.Mental - PlayerStatsMentalHealth.expectationOffset;
				float target = Mathf.Clamp(50f - raw / 1.5f * 50f, 0f, 100f);
				return target < ExpectationNow() - 0.05f;
			}
			catch (Exception) { return false; }
		}

		/// <summary>With Happiest or Raise set, an item that makes you unhappy ("bad" or worse in the game's tooltip) is never used;
		/// with Raise, neither is one that would lower the expectation level. Switch to another mode to use them.</summary>
		private static bool Avoided(Cand c)
		{
			if (!WantsHappiest()) return false;
			if (c.Mental > ToolTip.bad) return true;
			return Goal.Value == ExpectGoal.Raise && Lowers(c);
		}

		/// <summary>The game's expectation level (0-100). The achievements need above 99.75 (max) or below 0.25 (min).</summary>
		internal static float ExpectationNow()
		{
			try { return PlayerStats.instance.mentalHealth.expectationLevel; } catch (Exception) { return 25f; }
		}

		internal static bool GoalReached()
		{
			float e = ExpectationNow();
			return Goal.Value == ExpectGoal.Raise ? e > 99.75f : Goal.Value == ExpectGoal.Lower && e < 0.25f;
		}

		/// <summary>A goal is set and not reached yet.</summary>
		internal static bool GoalActive()
		{
			return Goal.Value != ExpectGoal.Off && !GoalReached();
		}

		private List<ItemData> ListItems()
		{
			var list = new List<ItemData>();
			if (slotItemData == null) return list;
			foreach (SlotController sc in Inventory.instance.AllSlots(false, true))
			{
				if (sc == null) continue;
				ItemData d = slotItemData(sc);
				if (d != null && d.amount > 0) list.Add(d);
			}
			return list;
		}

		// Sight check, once per frame (it is asked for every item). Witness.IsWitnessed is not used: it reports a crime to the witness.
		private static int seenFrame = -1; private static bool seen;
		private static bool Seen()
		{
			if (seenFrame != Time.frameCount) { seenFrame = Time.frameCount; try { seen = Sight.Check(true, true, true).Seen; } catch (Exception) { seen = false; } }
			return seen;
		}

		private static ItemConsumable ConsumableOf(ItemData d, out Item used, out object[] usedMeta)
		{
			used = null; usedMeta = null;
			if (d == null || !d.IsInSlot || !ItemMetaUtilities.AllowsUse(d.meta)) return null;
			if (d.owner > 1 && (!UseStolen.Value || (StolenUnwitnessed.Value && Seen()))) return null;   // somebody else's (stolen goods)
			used = d.GetUsedItem(out usedMeta, out ItemLiquidData _);
			if (used == null || used.Actions == null || used.Actions.Length == 0) return null;
			ItemConsumable c = used.FirstAction as ItemConsumable;
			if (c == null) return null;
			c.meta = usedMeta;
			string why;
			if (!c.CanUse(d, out why)) return null;
			return c;
		}

		private static bool Harmful(ItemConsumable c)
		{
			return !c.IsHarmless();
		}

		private bool HealingAvailable(List<ItemData> items)
		{
			foreach (ItemData d in items)
			{
				Item used; object[] meta;
				ItemConsumable c = ConsumableOf(d, out used, out meta);
				if (c == null) continue;
				if (c.GetHealth() > 0f && c.Bleeding <= 0f && c.SpecialEffectName != ItemConsumable.SpecialEffect.Radiation) return true;
			}
			return false;
		}

		private static bool ServesNeed(ItemConsumable c, string need)
		{
			switch (need)
			{
				case "Hunger": return c.GetFood() > 0f;
				case "Thirst": return c.GetDrink() > 0f;
				case "Tiredness": return c.Tiredness < 0f;
				case "Health": return c.GetHealth() > 0f;
				case "Bleeding": return c.GetBleeding() < 0f;
				case "Mood": return c.Depression < 0f;
				case "Radiation": return c.SpecialEffectName == ItemConsumable.SpecialEffect.Radiation && c.SpecialEffectAmount < 0f;
				case "Hygiene": return c.GetHygiene() > 0f;
				case "Alcohol": return c.GetAlcohol() > 0f;
				case "Smoking": return c.GetNicotine() > 0f;
				case "Mushrooms": return c.GetHigh() > 0f || c.GetHighOrangeNormal() > 0f;
				default: return false;
			}
		}

		private static bool IsSubstance(ItemConsumable c)
		{
			return c.Intoxication != 0f || c.High != 0f || c.HighOrange != 0f || c.HighOrangeBad != 0f || c.SMV > 0f || c.SMVProgressionRate > 0f
				|| c.Nicotine != 0f || c.AlcoholAddiction != 0f || c.MushroomAddiction != 0f || c.SmokingAddiction != 0f;
		}

		// The safety rules, shared by the inventory search and the bank search.
		private static bool Suitable(ItemConsumable c, Need need, bool healingAround)
		{
			bool addiction = need.Id == "Alcohol" || need.Id == "Smoking" || need.Id == "Mushrooms";
			PlayerStats ps = PlayerStats.instance;
			if (!ServesNeed(c, need.Id)) return false;
			if (c.Type == ItemConsumable.ConsumableType.Container || c.Type == ItemConsumable.ConsumableType.Slaughter) return false;
			bool radCure = need.Id == "Radiation";
			if (c.SpecialEffectName == ItemConsumable.SpecialEffect.SleepingPills || c.SpecialEffectName == ItemConsumable.SpecialEffect.Laxative || (c.SpecialEffectName == ItemConsumable.SpecialEffect.Radiation && !radCure)) return false;
			if (radCure && c.GetAlcohol() > 0f && (!RadiationAlcohol.Value || ps.alcohol.AlcoholInBlood + ps.alcohol.AlcoholDrunk + c.GetAlcohol() >= RadiationMaxAlcohol.Value)) return false;
			if (!addiction && !(radCure && RadiationAlcohol.Value) && IsSubstance(c)) return false;
			if (!CaffeineSafe(c, ps)) return false;                          // never: it can stop your heart                  // no beer for hunger, no cigarette for tiredness
			if (Harmful(c) && !(HarmfulIfHealing.Value && healingAround)) return false;
			if (NoOverfill.Value && Overfills(c, ps) && !(exhausted && need.Id == "Tiredness")) return false;
			if (need.Id == "Hunger" || need.Id == "Thirst")
			{
				float after = ps.hungerAndThirst.GetToiletNeedAfter(c);   // do not eat yourself into the toilet
				if (after > 90f && after > Math.Max(ps.hungerAndThirst.Bladder, ps.hungerAndThirst.Bowel)) return false;
			}
			return true;
		}

		// Too much coffee: rest above the top of the bar (tiredness below -100) with more still kicking in costs health
		// (PlayerStatsTiredness.UpdateStats), and every bit of extra rest is owed back later as sleep debt. Count what is
		// still being absorbed (tirednessToAdd) plus the whole effect of this item, and never go past a full rest bar.
		// While an earlier energy item is still kicking in, no new one is used. This rule is not switched off by anything.
		internal static bool CaffeineSafe(ItemConsumable c, PlayerStats ps)
		{
			try
			{
				bool energy = c.Tiredness < 0f || (c.SpecialEffectName == ItemConsumable.SpecialEffect.Coffee && c.SpecialEffectAmount > 0f);
				if (!energy) return true;
				PlayerStatsTiredness t = ps.tiredness;
				if (t.tirednessToAdd < -1f) return false;
				float extra = (c.Tiredness < 0f ? c.Tiredness : 0f) - (c.SpecialEffectName == ItemConsumable.SpecialEffect.Coffee ? Math.Abs(c.SpecialEffectAmount) * 0.0025f : 0f);
				return t.currentStatus + t.tirednessToAdd + extra >= 0f;
			}
			catch (Exception) { return true; }
		}

		// True when using the item would take a need bar past 100: the extra food or drink would spill into the toilet needs
		// (PlayerStatsHungerAndThirst.UpdateValues) and extra rest or cleanliness would be wasted. Every bar the item touches counts.
		internal static bool Overfills(ItemConsumable c, PlayerStats ps)
		{
			try
			{
				if (c.GetFood() > ps.hungerAndThirst.Hunger + 0.5f && c.GetFood() > 0f) return true;      // satiety bar = 100 - Hunger
				if (c.GetDrink() > ps.hungerAndThirst.Thirst + 0.5f && c.GetDrink() > 0f) return true;    // hydration bar = 100 - Thirst
				if (c.GetHygiene() > 0f && ps.hygiene.Hygiene + c.GetHygiene() > 100.5f) return true;
				if (c.Tiredness < 0f && ps.tiredness.currentStatus + c.Tiredness * 0.3f < -0.5f) return true;   // rest bar = 100 - currentStatus
			}
			catch (Exception) { }
			return false;
		}

		private Cand FindBest(List<ItemData> items, Need need, bool healingAround)
		{
			picking = need.Id;
			Cand best = null;
			foreach (ItemData d in items)
			{
				Item used; object[] meta;
				ItemConsumable c = ConsumableOf(d, out used, out meta);
				if (c == null || !Suitable(c, need, healingAround) || InList(NeverUse, used, d.item)) continue;
				ItemPerishabledata p = meta != null ? ItemMetaUtilities.GetMetaOfType<ItemPerishabledata>(meta) : null;
				var cand = new Cand
				{
					Data = d, Consumable = c, Used = used, Value = used.Value,
					Left = p == null ? float.MaxValue : p.integrity / Mathf.Max(0.0001f, p.integrityLossPerHour),
					Mental = c.GetMentalHealt(used.ID, p), First = InList(UseFirst, used, d.item), Quality = QualityOf(meta)
				};
				if (Avoided(cand)) continue;
				if (best == null || Better(cand, best)) best = cand;
			}
			return best;
		}

		// ---- Bank Inventory (optional) -----------------------------------------------------------------------------

		private static Type bankType; private static PropertyInfo bankInstance; private static bool bankLooked;
		private readonly Dictionary<int, float> bankCooldown = new Dictionary<int, float>();

		private static Storage BankOrNull()
		{
			try
			{
				if (!bankLooked)
				{
					bankLooked = true;
					foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
					{
						bankType = a.GetType("BankInventoryMod.BankStorage", false);
						if (bankType != null) { bankInstance = bankType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static); break; }
					}
				}
				return bankInstance != null ? bankInstance.GetValue(null, null) as Storage : null;
			}
			catch (Exception) { return null; }
		}

		/// <summary>Moves one unit of the best suitable item from the bank into the inventory. Same checks as for inventory items,
		/// except the game's per-slot CanUse (it needs the slot's item object); an item that still cannot be used waits 2 minutes before it is fetched again.</summary>
		private bool FetchFromBank(Need need, bool healingAround)
		{
			return FetchFrom(BankOrNull(), bankCooldown, "the bank", need, healingAround);
		}

		private readonly Dictionary<int, float> packCooldown = new Dictionary<int, float>();

		/// <summary>Backpack items whose slot has no UI object yet (the game only lists items through that) are invisible to ListItems.
		/// Move one unit of the best one into the inventory, the same way the bank does. Runs before the bank.</summary>
		private bool FetchFromBackpack(Need need, bool healingAround)
		{
			return FetchFrom(PackOrNull(), packCooldown, "the backpack", need, healingAround);
		}

		private static Storage PackOrNull()
		{
			try { return BackpackStorage.instance != null ? BackpackStorage.instance.GetStorage() : null; } catch (Exception) { return null; }
		}

		private bool FetchFrom(Storage bank, Dictionary<int, float> bankCooldown, string from, Need need, bool healingAround, Cand beat = null)
		{
			picking = need.Id;
			if (bank == null || bank.Slots == null) return false;
			Cand bestCand = null; SlotController bestSlot = null;
			foreach (SlotController sc in bank.Slots)
			{
				ItemStack st = sc != null ? sc.itemStack : null;
				if (st == null || st.itemId < 0 || st.itemAmount <= 0 || st.itemId == 14930) continue;   // 14930 = the Backpack item
				float until;
				if (bankCooldown.TryGetValue(st.itemId, out until) && Time.unscaledTime < until) continue;
				if (st.itemReference == null) st.SetItemReference();
				Item item = st.itemReference != null ? st.itemReference.Item : null;
				if (item == null || item.Actions == null || item.Actions.Length == 0) continue;
				object[] meta = st.Meta;
				if (meta != null && !ItemMetaUtilities.AllowsUse(meta)) continue;
				if (st.ownerId > 1 && (!UseStolen.Value || (StolenUnwitnessed.Value && Seen()))) continue;
				Item used = item; object[] usedMeta = meta;
				ItemLiquidData liq = meta != null ? ItemMetaUtilities.GetMetaOfType<ItemLiquidData>(meta) : null;
				if (liq != null && liq.liquidItem != null && liq.liquidItem.Item != null && liq.GetLiquidAmount(st.itemAmount) > 0f)
				{
					used = liq.liquidItem.Item;
					usedMeta = (liq.liquidItemMeta != null && liq.liquidItemMeta.Length != 0) ? liq.liquidItemMeta : meta;
				}
				if (used.Actions == null || used.Actions.Length == 0) continue;
				ItemConsumable c = used.FirstAction as ItemConsumable;
				if (c == null) continue;
				c.meta = usedMeta;
				if (!Suitable(c, need, healingAround) || InList(NeverUse, used, item)) continue;
				ItemPerishabledata p = usedMeta != null ? ItemMetaUtilities.GetMetaOfType<ItemPerishabledata>(usedMeta) : null;
				var cand = new Cand
				{
					Consumable = c, Used = used, Value = used.Value,
					Left = p == null ? float.MaxValue : p.integrity / Mathf.Max(0.0001f, p.integrityLossPerHour),
					Mental = c.GetMentalHealt(used.ID, p), First = InList(UseFirst, used, item), Quality = QualityOf(meta)
				};
				if (Avoided(cand)) continue;
				if (beat != null && !(cand.Mental < beat.Mental - 0.001f)) continue;   // only a happier item is worth fetching over the one at hand
				if (bestCand == null || Better(cand, bestCand)) { bestCand = cand; bestSlot = sc; }
			}
			if (bestSlot == null) return false;
			ItemStack stack = bestSlot.itemStack;
			Item pull = stack.itemReference.Item;
			if (!Inventory.instance.InventoryIsNotFull(pull.ID, stack.ownerId, 1, stack.Meta)) return false;
			int remaining = ItemOperations.AddItemAndReturnRemaining(pull, stack.ownerId, null, Item.CloneMeta(stack.Meta), 1);
			if (remaining > 0) return false;
			bankCooldown[stack.itemId] = Time.unscaledTime + 120f;
			stack.itemAmount -= 1;
			if (stack.itemAmount <= 0) bestSlot.RemoveItem();
			else if (bestSlot.slot != null) bestSlot.slot.UpdateSlot();
			Logger.LogInfo("Auto Consume: took " + bestCand.Used.Title + " from " + from + " for " + need.Id + ".");
			return true;
		}

		private static bool Better(Cand a, Cand b)
		{
			if (a.First != b.First) return a.First;   // the UseFirst list beats everything
			// Tired: for hunger and thirst, food and drinks that also give rest come first (the most rest first)
			try
			{
				if (PreferEnergy.Value && (picking == "Hunger" || picking == "Thirst") && RestBar(PlayerStats.instance) <= PreferEnergyBelow.Value)
				{
					float ra = Math.Max(0f, -a.Consumable.Tiredness), rb = Math.Max(0f, -b.Consumable.Tiredness);
					if (Math.Abs(ra - rb) > 0.001f) return ra > rb;
				}
			}
			catch (Exception) { }
			// Each use moves the expectation level toward a value set by the item's mood number (the game's
			// CalculateNewExpectationLevel): a nicer item (lower number) pulls it up, a worse one pulls it down.
			if (GoalActive() && Math.Abs(a.Mental - b.Mental) > 0.001f)
				return Goal.Value == ExpectGoal.Raise ? a.Mental < b.Mental : a.Mental > b.Mental;
			switch (Mode.Value)
			{
				case PickMode.Happiest:
					if (Math.Abs(a.Mental - b.Mental) > 0.001f) return a.Mental < b.Mental;
					break;
				case PickMode.Unhappiest:
					if (Math.Abs(a.Mental - b.Mental) > 0.001f) return a.Mental > b.Mental;
					break;
				case PickMode.KeepLevel:
					// First anything that does not lower the expectation level; lowering items are the last resort.
					bool aLowers = Lowers(a), bLowers = Lowers(b);
					if (aLowers != bLowers) return bLowers;
					if (Math.Abs(a.Mental - b.Mental) > 0.001f)
					{
						// Among lowering items the nicest does the least damage. For a low mood, the nicest helps most.
						if (aLowers || picking == "Mood") return a.Mental < b.Mental;
						// Otherwise take the plainest item that still holds the level, and save the nicer ones for later.
						return a.Mental > b.Mental;
					}
					break;
				case PickMode.Cheapest:
					if (a.Value != b.Value) return a.Value < b.Value;
					break;
				case PickMode.LowestQuality:
					if (Math.Abs(a.Quality - b.Quality) > 0.001f) return a.Quality < b.Quality;
					break;
			}
			if (Math.Abs(a.Left - b.Left) > 0.001f) return a.Left < b.Left;   // spoils first
			return a.Value < b.Value;                                           // then the cheaper one
		}

		private void Use(Cand c, Need need)
		{
			string name = c.Used != null ? c.Used.Title : "item";
			ItemInfo.instance.UseItemDirectly(c.Data);
			Logger.LogInfo("Auto Consume: used " + name + " for " + need.Id + ".");
			if (Notify.Value && Notifications.instance != null) Notifications.instance.CreateNotification("Auto Consume", name);
		}

		// Same thing the game does when the bladder overflows and there is a bottle: pee into it. Never soils you if there is none.
		private bool RelieveBladder()
		{
			PlayerStatsHungerAndThirst h = PlayerStats.instance.hungerAndThirst;
			if (Toilet.currentToilet != null) return false;
			if (Sight.Check(true, true, true).Seen) return false;   // not with a person or camera looking
			ItemReference urine = h.GetUrine();
			if (urine == null || urine.Item == null) return false;
			float rest;
			if (!ItemOperations.AddLiquid(urine.Item, 1.5f, out rest)) return false;
			PlayerStats.instance.mentalHealth.ChangeMentalHealthTarget(10f);
			PlayerStats.instance.hygiene.UpdateValues(-20f);
			PlayerStats.instance.OnPublicDefecation();
			if (h.urineSound != null) h.urineSound.PlayMisc(PlayerLocator.instance.gameObject, parentToParent: true);
			h.Bladder = 0f;
			Logger.LogInfo("Auto Consume: relieved the bladder into a bottle.");
			if (Notify.Value && Notifications.instance != null) Notifications.instance.CreateNotification("Auto Consume", "Used a bottle");
			return true;
		}

		private void LogStatus()
		{
			try
			{
				var sb = new System.Text.StringBuilder("Auto Consume: nothing more to do.");
				foreach (Need n in Needs)
					sb.Append(' ').Append(n.Id).Append(' ').Append(Mathf.RoundToInt(n.Value(PlayerStats.instance))).Append(n.Craving ? "/>=" : "/<=").Append(Mathf.RoundToInt(n.Limit.Value)).Append(n.On.Value ? "" : "(off)").Append(';');
				Logger.LogInfo(sb.ToString());
			}
			catch (Exception) { }
		}

		internal void NowFromPanel() { burst = true; nextBurst = 0f; }

		// ---- inventory panel -----------------------------------------------------------------------------------------
		// Styled after the game's own menus: dark panels with thin borders, amber tabs, typewriter font, capital labels.

		private static readonly Color Bg = new Color32(26, 26, 26, 250);
		private static readonly Color Inset = new Color32(18, 18, 18, 255);
		private static readonly Color Line = new Color32(74, 58, 34, 255);
		private static readonly Color Amber = new Color32(196, 124, 24, 255);
		private static readonly Color AmberDark = new Color32(98, 62, 16, 255);
		private static readonly Color AmberHot = new Color32(138, 88, 20, 255);
		private static readonly Color TextLight = new Color32(236, 220, 186, 255);
		private static readonly Color TextDim = new Color32(168, 152, 122, 255);

		private bool open, positioned;
		private Vector2 scroll;
		private Rect box = new Rect(12f, 120f, 330f, 0f);
		private bool stylesReady;
		private GUIStyle sWindow, sButton, sTab, sTabOn, sLabel, sHead, sTitle, sValue, sSliderTrack, sThumb;
		private Texture2D tAmber, tInset, tLine, tAmberDark, tText;
		private Font font;

		private static Texture2D Solid(Color c)
		{
			var t = new Texture2D(1, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
			t.SetPixel(0, 0, c); t.Apply();
			t.hideFlags = HideFlags.HideAndDontSave;
			return t;
		}

		// A small texture with a 1 px border, for a 9-slice style.
		private static Texture2D Bordered(Color fill, Color border)
		{
			var t = new Texture2D(6, 6, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
			for (int y = 0; y < 6; y++)
				for (int x = 0; x < 6; x++)
					t.SetPixel(x, y, (x == 0 || y == 0 || x == 5 || y == 5) ? border : fill);
			t.Apply();
			t.hideFlags = HideFlags.HideAndDontSave;
			return t;
		}

		private static Font FindGameFont()
		{
			try
			{
				foreach (TMPro.TextMeshProUGUI t in Resources.FindObjectsOfTypeAll<TMPro.TextMeshProUGUI>())
					if (t != null && t.font != null && t.font.sourceFontFile != null) return t.font.sourceFontFile;
			}
			catch (Exception) { }
			return null;
		}

		private void MakeStyles()
		{
			if (stylesReady) return;
			stylesReady = true;
			font = FindGameFont();
			if (font == null) font = Font.CreateDynamicFontFromOSFont(new[] { "Courier New", "Consolas", "Lucida Console" }, 13);
			tAmber = Solid(Amber); tInset = Solid(Inset); tLine = Solid(Line); tAmberDark = Solid(AmberDark); tText = Solid(TextLight);

			sWindow = new GUIStyle { border = new RectOffset(1, 1, 1, 1), padding = new RectOffset(10, 10, 34, 10) };
			sWindow.normal.background = Bordered(Bg, Line);
			sWindow.onNormal.background = sWindow.normal.background;

			sLabel = new GUIStyle { font = font, fontSize = 12, alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Clip };
			sLabel.normal.textColor = TextLight;
			sValue = new GUIStyle(sLabel) { alignment = TextAnchor.MiddleRight };
			sValue.normal.textColor = Amber;
			sHead = new GUIStyle(sLabel) { fontSize = 11, fontStyle = FontStyle.Bold };
			sHead.normal.textColor = Amber;
			sTitle = new GUIStyle(sLabel) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
			sTitle.normal.textColor = new Color32(30, 18, 4, 255);

			sButton = new GUIStyle { font = font, fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, border = new RectOffset(1, 1, 1, 1), padding = new RectOffset(8, 8, 5, 5) };
			sButton.normal.background = Bordered(AmberDark, Amber);
			sButton.hover.background = Bordered(AmberHot, Amber);
			sButton.active.background = Bordered(Amber, Amber);
			sButton.normal.textColor = TextLight; sButton.hover.textColor = Color.white; sButton.active.textColor = new Color32(30, 18, 4, 255);

			sTab = new GUIStyle(sButton);
			sTab.normal.background = Bordered(new Color32(34, 28, 20, 255), Line);
			sTab.hover.background = Bordered(AmberDark, Amber);
			sTab.normal.textColor = TextDim;
			sTabOn = new GUIStyle(sButton);
			sTabOn.normal.background = Bordered(Amber, Amber);
			sTabOn.hover.background = sTabOn.normal.background;
			sTabOn.normal.textColor = new Color32(30, 18, 4, 255); sTabOn.hover.textColor = sTabOn.normal.textColor;

			sSliderTrack = new GUIStyle { fixedHeight = 12f };
			sThumb = new GUIStyle { fixedWidth = 8f, fixedHeight = 14f };
			sThumb.normal.background = tAmber; sThumb.hover.background = Solid(new Color32(230, 160, 50, 255)); sThumb.active.background = sThumb.hover.background;
		}

		private void OnGUI()
		{
			try
			{
				if (!ShowPanel.Value || GameUIController.instance == null || !GameUIController.instance.InventoryIsVisible()) return;
				MakeStyles();
				float s = Mathf.Max(1f, Screen.height / 1080f);
				Matrix4x4 old = GUI.matrix;
				GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
				if (!open)
				{
					positioned = false;
					// bottom left, above the flashlight icon: the top left is where the game's notifications appear
					if (GUI.Button(new Rect(12f, Screen.height / s - 230f, 150f, 28f), "AUTO CONSUME", sButton)) open = true;
				}
				else
				{
					box.width = 330f;
					box.height = Mathf.Min(590f, Screen.height / s - 260f);
					if (!positioned) { positioned = true; box.x = 12f; box.y = Screen.height / s - 170f - box.height; }
					box = GUI.Window(80211, box, Window, GUIContent.none, sWindow);
				}
				GUI.matrix = old;
			}
			catch (Exception) { }
		}

		private bool Check(string label, bool value)
		{
			Rect r = GUILayoutUtility.GetRect(10f, 20f, GUILayout.ExpandWidth(true));
			Rect b = new Rect(r.x, r.y + 3f, 14f, 14f);
			if (Event.current.type == EventType.Repaint)
			{
				GUI.DrawTexture(b, tLine);
				GUI.DrawTexture(new Rect(b.x + 1f, b.y + 1f, 12f, 12f), tInset);
				if (value) GUI.DrawTexture(new Rect(b.x + 3f, b.y + 3f, 8f, 8f), tAmber);
			}
			GUI.Label(new Rect(r.x + 22f, r.y, r.width - 22f, r.height), label.ToUpperInvariant(), sLabel);
			if (Event.current.type == EventType.MouseUp && r.Contains(Event.current.mousePosition)) { value = !value; Event.current.Use(); }
			return value;
		}

		private static int Count(string t) { int n = 0; if (!string.IsNullOrEmpty(t)) foreach (string p in t.Split(';')) if (p.Trim().Length > 0) n++; return n; }

		private float LimitSlider(float v, float current)
		{
			Rect r = GUILayoutUtility.GetRect(10f, 16f, GUILayout.ExpandWidth(true));
			Rect track = new Rect(r.x + 22f, r.y + 4f, r.width - 22f, 8f);
			if (Event.current.type == EventType.Repaint)
			{
				GUI.DrawTexture(track, tLine);
				GUI.DrawTexture(new Rect(track.x + 1f, track.y + 1f, track.width - 2f, 6f), tInset);
				GUI.DrawTexture(new Rect(track.x + 1f, track.y + 1f, (track.width - 2f) * Mathf.Clamp01(v / 100f), 6f), tAmberDark);
				GUI.DrawTexture(new Rect(track.x + 1f + (track.width - 3f) * Mathf.Clamp01(current / 100f), track.y - 2f, 2f, 12f), tText);   // where the bar is now
			}
			Rect hit = new Rect(track.x, r.y, track.width, r.height);
			return Mathf.Round(GUI.HorizontalSlider(hit, v, 0f, 100f, sSliderTrack, sThumb));
		}

		private void Window(int id)
		{
			// title bar
			Rect bar = new Rect(1f, 1f, box.width - 2f, 26f);
			GUI.DrawTexture(bar, tAmber);
			GUI.Label(bar, "AUTO CONSUME", sTitle);
			if (GUI.Button(new Rect(box.width - 28f, 3f, 22f, 22f), "X", sButton)) open = false;
			GUI.DragWindow(new Rect(0f, 0f, box.width - 32f, 28f));

			scroll = GUILayout.BeginScrollView(scroll, false, false, GUIStyle.none, GUIStyle.none);
			AutoOn.Value = Check("Automatic - every " + Interval.Value.ToString("0.#") + " s", AutoOn.Value);
			HarmfulIfHealing.Value = Check("Harmful items only with healing", HarmfulIfHealing.Value);
			Variety.Value = Check("Food variety restores mood", Variety.Value);

			GUILayout.Space(8f);
			GUILayout.Label("USE FIRST", sHead);
			GUILayout.Space(2f);
			GUILayout.BeginHorizontal();
			string[] names = { "SPOILS FIRST", "HAPPIEST", "UNHAPPIEST" };
			for (int i = 0; i < names.Length; i++)
				if (GUILayout.Button(names[i], (int)Mode.Value == i ? sTabOn : sTab) && (int)Mode.Value != i) Mode.Value = (PickMode)i;
			GUILayout.EndHorizontal();
			GUILayout.BeginHorizontal();
			string[] names2 = { "CHEAPEST", "WORST QUALITY" };
			for (int i = 0; i < names2.Length; i++)
				if (GUILayout.Button(names2[i], (int)Mode.Value == i + 3 ? sTabOn : sTab) && (int)Mode.Value != i + 3) Mode.Value = (PickMode)(i + 3);
			GUILayout.EndHorizontal();
			if (GUILayout.Button("KEEP EXPECTATIONS", Mode.Value == PickMode.KeepLevel ? sTabOn : sTab)) Mode.Value = PickMode.KeepLevel;
			if (Mode.Value == PickMode.KeepLevel)
				GUILayout.Label(GoalActive() ? "The goal below wins until it is reached." : "Lowering items only if nothing else.", sValue);
			if (!string.IsNullOrEmpty(NeverUse.Value) || !string.IsNullOrEmpty(UseFirst.Value))
				GUILayout.Label("Lists (config): never " + Count(NeverUse.Value) + ", first " + Count(UseFirst.Value), sValue);

			GUILayout.Space(8f);
			GUILayout.Label("ENERGY  (rest " + Mathf.RoundToInt(PlayerStats.instance != null ? RestBar(PlayerStats.instance) : 0f) + ")", sHead);
			GUILayout.Space(2f);
			GUILayout.BeginHorizontal();
			PreferEnergy.Value = Check("Energy food/drink when tired", PreferEnergy.Value);
			if (PreferEnergy.Value) GUILayout.Label("below " + Mathf.RoundToInt(PreferEnergyBelow.Value), sValue, GUILayout.Width(86f));
			GUILayout.EndHorizontal();
			if (PreferEnergy.Value) PreferEnergyBelow.Value = LimitSlider(PreferEnergyBelow.Value, PlayerStats.instance != null ? RestBar(PlayerStats.instance) : 0f);
			GUILayout.BeginHorizontal();
			StayAwake.Value = Check("Stay awake (don't pass out)", StayAwake.Value);
			if (StayAwake.Value) GUILayout.Label("below " + Mathf.RoundToInt(StayAwakeBelow.Value), sValue, GUILayout.Width(86f));
			GUILayout.EndHorizontal();
			if (StayAwake.Value) StayAwakeBelow.Value = Mathf.Min(50f, LimitSlider(StayAwakeBelow.Value, PlayerStats.instance != null ? RestBar(PlayerStats.instance) : 0f));
			GUILayout.Label("Never more coffee than fills the rest bar.", sValue);

			GUILayout.Space(8f);
			GUILayout.Label("EXPECTATIONS  (now " + Mathf.RoundToInt(ExpectationNow()) + ")", sHead);
			GUILayout.Space(2f);
			GUILayout.BeginHorizontal();
			string[] gnames = { "OFF", "RAISE", "LOWER" };
			for (int i = 0; i < gnames.Length; i++)
				if (GUILayout.Button(gnames[i], (int)Goal.Value == i ? sTabOn : sTab) && (int)Goal.Value != i) Goal.Value = (ExpectGoal)i;
			GUILayout.EndHorizontal();
			if (Goal.Value != ExpectGoal.Off)
			{
				GoalExtra.Value = Check("Also top up before the limit", GoalExtra.Value);
				GUILayout.Label(GoalReached() ? "Goal reached." : (Goal.Value == ExpectGoal.Raise ? "Using the nicest items until 100." : "Using the worst items until 0."), sValue);
			}

			GUILayout.Space(10f);
			GUILayout.Label("USE WHEN THE BAR DROPS TO...", sHead);
			GUILayout.Space(2f);
			foreach (Need n in Needs)
			{
				GUILayout.BeginHorizontal();
				n.On.Value = Check(n.Label, n.On.Value);
				if (n.On.Value) GUILayout.Label((n.Craving ? "above " : "below ") + Mathf.RoundToInt(n.Limit.Value), sValue, GUILayout.Width(86f));
				GUILayout.EndHorizontal();
				if (n.On.Value) n.Limit.Value = LimitSlider(n.Limit.Value, PlayerStats.instance != null ? n.Value(PlayerStats.instance) : 0f);
				GUILayout.Space(3f);
			}
			GUILayout.EndScrollView();

			GUILayout.Space(6f);
			if (GUILayout.Button("CHECK NOW  (" + Hotkey.Value + ")", sButton)) NowFromPanel();
		}
	}
}
