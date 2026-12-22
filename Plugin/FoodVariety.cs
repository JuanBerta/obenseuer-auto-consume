using System;
using System.Collections.Generic;
using HarmonyLib;
using OS.Items;
using UnityEngine;

namespace AutoConsumeMod
{
	/// <summary>
	/// Variety: the game keeps, per item, a "used recently" number (usedItems). The higher it is, the less that item
	/// lifts your mood, and it only wears off with time. Here, eating one food also wears it off every OTHER food,
	/// so you get the mood back faster by eating different things. It never makes a food better than a fresh one.
	/// Works however the food was eaten: by hand or by Auto Consume.
	/// </summary>
	[HarmonyPatch]
	internal static class FoodVariety
	{
		// Runs right after the game has recorded the meal.
		[HarmonyPatch(typeof(PlayerStatsMentalHealth), "UpdateValues")]
		[HarmonyPostfix]
		private static void AfterMeal(PlayerStatsMentalHealth __instance, ItemData itemData, ItemConsumable itemConsumable)
		{
			try
			{
				if (!AutoConsumePlugin.Variety.Value) return;
				if (itemData == null || itemData.item == null || itemConsumable == null || itemConsumable.Type != ItemConsumable.ConsumableType.Food) return;
				// The same formula the game uses to add to the eaten food: a bigger meal gives back more.
				float back = Mathf.Abs(3600f * (itemConsumable.GetAmountOfNutrition() / 5f)) * AutoConsumePlugin.VarietyStrength.Value;
				if (back <= 0f) return;
				foreach (int id in new List<int>(__instance.usedItems.Keys))   // a copy: entries are removed while looping
				{
					if (id == itemData.item.ID || !IsFood(id)) continue;
					float left = __instance.usedItems[id] - back;
					if (left > 0f) __instance.usedItems[id] = left;
					else __instance.usedItems.Remove(id);
				}
			}
			catch (Exception e) { AutoConsumePlugin.Warn("Food variety: " + e.Message); }
		}

		private static bool IsFood(int id)
		{
			Item item = ItemDatabase.instance.FetchItemByID(id);
			if (item == null || item.Actions == null || item.Actions.Length == 0) return false;
			ItemConsumable c = item.FirstAction as ItemConsumable;
			return c != null && c.Type == ItemConsumable.ConsumableType.Food;
		}
	}
}
