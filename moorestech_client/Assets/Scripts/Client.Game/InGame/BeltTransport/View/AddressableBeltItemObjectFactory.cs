using System.Collections.Generic;
using Client.Common.Asset;
using Client.Game.InGame.Context;
using CommandForgeGenerator.Command;
using Core.Master;
using UnityEngine;

namespace Client.Game.InGame.BeltTransport.View
{
    // 種類にモデルがあればそのprefab、無ければテクスチャを貼る既定のアイテムprefabを置く。prefabは種類ごとに初回だけ同期で読む(列車のTrainCarObjectFactoryと同形)
    // Places the kind's model prefab when it has one, otherwise the default item prefab with the kind's texture; each prefab is loaded synchronously once per kind (same shape as TrainCarObjectFactory)
    // 置いた表示物は区画ごとの親の下に集め、スキットのエンティティ窓口は全区画の親ごと表示を切り替える
    // Placed objects are gathered under per-chunk parents, and the skit's entity window toggles all of those parents
    public sealed class AddressableBeltItemObjectFactory : IBeltItemObjectFactory, ISkitEntityObjectControl
    {
        private const string DefaultItemPrefabPath = "Vanilla/Game/ItemEntity";
        private const string ParentName = "BeltTransportItems";
        private const string MissingItemObjectName = "MissingBeltItem";

        // 1マスに1個しか載らないので表示物を一辺2.4倍にして見やすくする(2026-10-14 ユーザー指示)。prefabの原点はキューブの底なので底面はベルト面に乗ったまま
        // Only one item fits a cell, so the object is shown 2.4x per side for legibility (user request 2026-10-14); the prefab origin is the cube bottom, so it still rests on the belt
        private const float DisplayScale = 2.4f;

        // 読み込み結果を種類ごとに持つ。失敗(null)もそのまま印として残し、読み直さない
        // Holds the load result per kind; a failure (null) stays as the mark and is never retried
        private bool _isDefaultItemPrefabLoaded;
        private GameObject _defaultItemPrefab;
        private readonly Dictionary<ItemId, GameObject> _modelPrefabByItem = new();
        // 数千個を1つの親に入れると階層の作り直しで生成1個が数msかかるため、32m区画ごとの別ルートに分ける
        // Thousands under one parent make each instantiate cost ms in hierarchy rebuilds, so split into separate roots per 32m chunk
        private const int ParentChunkSize = 32;
        private readonly Dictionary<Vector2Int, Transform> _parents = new();
        // アイテムは流れ続けて毎秒生成と破棄を繰り返すため、外した表示物はprefabごとに隠して取っておき使い回す
        // Items flow constantly and were created and destroyed every second, so removed objects are kept hidden per prefab and reused
        private readonly Dictionary<GameObject, Stack<GameObject>> _freeObjectsByPrefab = new();
        private readonly Stack<GameObject> _freePlaceholders = new();
        private bool _isActive = true;

        public IBeltItemObject Create(ItemId itemId, Vector3 position)
        {
            var modelPrefab = ResolveModelPrefab();
            if (modelPrefab != null) return new GameObjectBeltItemObject(Place(modelPrefab), FreeObjectsOf(modelPrefab));
            return CreateTextured();

            #region Internal

            // Addressableの読み込み結果は外部データ。失敗は種類ごとに1回だけログに残し、以後は既定のprefabへ落とす
            // The Addressable load result is external data; a failure is logged once per kind and later falls back to the default prefab
            GameObject ResolveModelPrefab()
            {
                if (_modelPrefabByItem.TryGetValue(itemId, out var cached)) return cached;
                var modelPath = MasterHolder.ItemMaster.GetItemMaster(itemId).AddressablePaths?.EntityModel;
                var loaded = string.IsNullOrEmpty(modelPath) ? null : AddressableLoader.LoadDefault<GameObject>(modelPath);
                if (!string.IsNullOrEmpty(modelPath) && loaded == null) Debug.LogError($"[BeltTransportView] failed to load the item model {modelPath} for item {itemId.AsPrimitive()}; showing the textured default instead.");
                _modelPrefabByItem[itemId] = loaded;
                return loaded;
            }

            IBeltItemObject CreateTextured()
            {
                var defaultItemPrefab = ResolveDefaultItemPrefab();
                // 既定prefabが読めなければ空の置き物で表示枠だけを保つ(理由は読み込み時に1回ログ済み)
                // Without the default prefab keep only an empty placeholder (the reason was logged once at load)
                if (defaultItemPrefab == null)
                {
                    if (!_freePlaceholders.TryPop(out var placeholder))
                    {
                        placeholder = new GameObject(MissingItemObjectName);
                        placeholder.transform.SetParent(Parent(position), false);
                    }
                    placeholder.transform.position = position;
                    placeholder.SetActive(true);
                    return new GameObjectBeltItemObject(placeholder, _freePlaceholders);
                }

                var itemObject = Place(defaultItemPrefab);
                var viewData = ClientContext.ItemImageContainer.GetItemView(itemId);
                itemObject.GetComponent<BeltItemTexturedObject>().SetTexture(viewData?.ItemTexture, itemId);
                return new GameObjectBeltItemObject(itemObject, FreeObjectsOf(defaultItemPrefab));
            }

            GameObject Place(GameObject prefab)
            {
                // 隠して取っておいた同じprefabの表示物があれば位置を移して出し直す。親の区画は整理用なので付け替えない
                // Reuse a hidden object of the same prefab by moving and showing it; its chunk parent is only for grouping, so keep it
                if (FreeObjectsOf(prefab).TryPop(out var reused))
                {
                    reused.transform.position = position;
                    reused.SetActive(true);
                    return reused;
                }
                var placed = Object.Instantiate(prefab, position, Quaternion.identity, Parent(position));
                placed.transform.localScale = prefab.transform.localScale * DisplayScale;
                return placed;
            }

            // 既定prefabの読み込み結果も外部データ。失敗は1回だけログに残す
            // The default prefab load result is external data too; a failure is logged once
            GameObject ResolveDefaultItemPrefab()
            {
                if (_isDefaultItemPrefabLoaded) return _defaultItemPrefab;
                _isDefaultItemPrefabLoaded = true;
                _defaultItemPrefab = AddressableLoader.LoadDefault<GameObject>(DefaultItemPrefabPath);
                if (_defaultItemPrefab == null) Debug.LogError($"[BeltTransportView] failed to load the default item prefab {DefaultItemPrefabPath}; belt items are shown as empty placeholders.");
                return _defaultItemPrefab;
            }

            #endregion
        }

        private Stack<GameObject> FreeObjectsOf(GameObject prefab)
        {
            if (_freeObjectsByPrefab.TryGetValue(prefab, out var freeObjects)) return freeObjects;
            freeObjects = new Stack<GameObject>();
            _freeObjectsByPrefab.Add(prefab, freeObjects);
            return freeObjects;
        }

        public void SetActive(bool enable)
        {
            _isActive = enable;
            foreach (var parent in _parents.Values) parent.gameObject.SetActive(enable);
        }

        private Transform Parent(Vector3 position)
        {
            // 置いた位置の区画の親を使う。動いて区画を跨いでも親は整理用なので付け替えない
            // Use the chunk parent of the placed position; parents are only for grouping, so items crossing chunks keep theirs
            var key = new Vector2Int(Mathf.FloorToInt(position.x / ParentChunkSize), Mathf.FloorToInt(position.z / ParentChunkSize));
            if (_parents.TryGetValue(key, out var parent)) return parent;
            var parentObject = new GameObject($"{ParentName}_{key.x}_{key.y}");
            parentObject.SetActive(_isActive);
            _parents.Add(key, parentObject.transform);
            return parentObject.transform;
        }
    }
}
