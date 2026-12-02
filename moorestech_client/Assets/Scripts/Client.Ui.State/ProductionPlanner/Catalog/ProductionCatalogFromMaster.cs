using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Core.Master;
using Core.Item.Interface;
using Game.Block.Interface.MachineUpgrade;
using Client.Ui.State.Recipe.Source;
using Client.Ui.State.Recipe.Data;
using Game.UnlockState;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Catalog
{
    /// <summary>
    /// マスタと解放状態から生産カタログを組む（解放済みのものだけを入れる）
    /// Builds the production catalog from master and unlock state (unlocked entries only)
    /// </summary>
    public static class ProductionCatalogFromMaster
    {
        public static ProductionCatalog Build(IGameUnlockStateData unlock, int moduleStackLimit, ILevelInheritanceCraftCapLookup craftCap, IItemStackLevelLookup itemStacks)
        {
            // 解放済みのブロックを加工機・取り方・ベルトへ振り分ける
            // Sort unlocked blocks into processors, sources and belts
            var processors = new Dictionary<Guid, ProductionMachine>();
            var sources = new List<ProductionSource>();
            var belts = new List<ProductionBelt>();
            foreach (var block in MasterHolder.BlockMaster.Blocks.Data)
            {
                if (!IsBlockUnlocked(block.BlockGuid)) continue; // silent-ok: 未解放のブロックは候補外 / 解放後に画面の候補へ出る
                if (ProductionBlockSpecReader.TryReadProcessor(block, out var machine)) processors[block.BlockGuid] = machine;
                sources.AddRange(ProductionBlockSpecReader.ReadSources(block));
                if (ProductionBlockSpecReader.TryReadBelt(block, out var belt)) belts.Add(belt);
            }

            return new ProductionCatalog(BuildRecipes(), sources, belts, BuildModules(), moduleStackLimit, BuildUnlockedItems());

            #region Internal

            bool IsBlockUnlocked(Guid blockGuid) => unlock.BlockUnlockStateInfos.TryGetValue(blockGuid, out var info) && info.IsUnlocked;

            List<ProductionRecipe> BuildRecipes()
            {
                // 解放済みレシピのうち、機械も解放済みのものを入れる。機械でないブロックを指すレシピはマスタの誤りとして知らせる
                // Add unlocked recipes whose machine is unlocked too; a recipe pointing at a non-machine block is a master error and is reported
                var recipes = new List<ProductionRecipe>();
                foreach (var recipe in MasterHolder.MachineRecipesMaster.MachineRecipes.Data)
                {
                    if (!unlock.MachineRecipeUnlockStateInfos.TryGetValue(recipe.MachineRecipeGuid, out var info) || !info.IsUnlocked) continue; // silent-ok: 未解放のレシピは候補外 / 解放後に工程の候補へ出る
                    if (!IsBlockUnlocked(recipe.BlockGuid)) continue; // silent-ok: 機械が使えないレシピは候補外 / 機械解放後に工程の候補へ出る
                    if (!processors.TryGetValue(recipe.BlockGuid, out var machine))
                    {
                        Debug.LogWarning($"[ProductionCatalogFromMaster] recipe {recipe.MachineRecipeGuid} points at block {recipe.BlockGuid}, which is not a processing machine; skipped");
                        continue;
                    }
                    var inheritance = MachineRecipeLevelInheritanceConversion.Convert(recipe, craftCap);
                    if (inheritance is LevelInheritanceMapping mapping)
                    {
                        for (var level = 1; level <= mapping.MaxCraftableLevel; level++) AddVariant(level);
                    }
                    else AddVariant(null);

                    void AddVariant(int? level)
                    {
                        recipes.Add(new ProductionRecipe(recipe.MachineRecipeGuid, machine, recipe.Time, Inputs(level), Outputs(level)));
                    }

                    List<MaterialAmount> Inputs(int? level)
                    {
                        // 消費しない入力（isRemain）は需要に入れない
                        // Inputs that are not consumed (isRemain) add no demand
                        var list = new List<MaterialAmount>();
                        for (var index = 0; index < recipe.InputItems.Length; index++)
                        {
                            var input = recipe.InputItems[index];
                            if (input.IsRemain.HasValue && input.IsRemain.Value) continue; // silent-ok: 消費されない投入物は必要量に入れない / 画面では消費量のみ表示する
                            list.Add(new MaterialAmount(MaterialKey.Item(MasterHolder.ItemMaster.GetItemGuid(MachineRecipeLevelInheritanceUtil.ResolveInputItemId(recipe, index, level))), input.Count));
                        }
                        foreach (var input in recipe.InputFluids) list.Add(new MaterialAmount(MaterialKey.Fluid(input.FluidGuid), input.Amount));
                        return list;
                    }

                    List<MaterialAmount> Outputs(int? level)
                    {
                        // アイテムは count、液体は amount。ゲーム（MachineOutputFactoryUtil）は percent を見ず count をそのまま出すので、計画もそれに合わせる
                        // Items use count and fluids amount; the game (MachineOutputFactoryUtil) ignores percent and emits count as is, so the plan follows it
                        var list = new List<MaterialAmount>();
                        for (var index = 0; index < recipe.OutputItems.Length; index++)
                        {
                            var item = MachineRecipeLevelInheritanceUtil.ResolveOutputItemId(recipe, index, level);
                            list.Add(new MaterialAmount(MaterialKey.Item(MasterHolder.ItemMaster.GetItemGuid(item)), recipe.OutputItems[index].Count));
                        }
                        foreach (var output in recipe.OutputFluids) list.Add(new MaterialAmount(MaterialKey.Fluid(output.FluidGuid), output.Amount));
                        return list;
                    }
                }
                return recipes;
            }

            List<ProductionModule> BuildModules()
            {
                // モジュールの節は任意。無いマスタではモジュールを選べない
                // The modules section is optional; a master without it offers no modules
                var modules = new List<ProductionModule>();
                var masterModules = MasterHolder.ItemMaster.Items.Modules;
                if (masterModules == null) return modules; // silent-ok: マスタに modules の節が無いだけ / 工程の設定でモジュール欄が空になり見える
                foreach (var module in masterModules)
                {
                    var itemId = MasterHolder.ItemMaster.GetItemId(module.ItemGuid);
                    if (!unlock.ItemUnlockStateInfos.TryGetValue(itemId, out var info) || !info.IsUnlocked) continue; // silent-ok: 未解放のモジュールは候補外 / 解放後に工程の候補へ出る
                    modules.Add(new ProductionModule(itemId, module, itemStacks.GetMaxStack(itemId)));
                }
                return modules;
            }

            HashSet<Guid> BuildUnlockedItems()
            {
                var items = new HashSet<Guid>();
                foreach (var (itemId, info) in unlock.ItemUnlockStateInfos)
                {
                    if (info.IsUnlocked) items.Add(MasterHolder.ItemMaster.GetItemGuid(itemId));
                }
                return items;
            }

            #endregion
        }
    }
}
