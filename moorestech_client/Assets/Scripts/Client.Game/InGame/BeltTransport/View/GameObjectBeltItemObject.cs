using System.Collections.Generic;
using UnityEngine;

namespace Client.Game.InGame.BeltTransport.View
{
    // 置いたモデルのGameObjectをそのまま表示物にする。外す時は壊さず隠して、同じprefabの空き置き場へ戻す
    // Uses the placed model GameObject directly; on removal it is hidden and returned to its prefab's free list instead of destroyed
    public sealed class GameObjectBeltItemObject : IBeltItemObject
    {
        private readonly GameObject _gameObject;
        private readonly Stack<GameObject> _freeList;

        public GameObjectBeltItemObject(GameObject gameObject, Stack<GameObject> freeList)
        {
            _gameObject = gameObject;
            _freeList = freeList;
        }

        public void SetPosition(Vector3 position)
        {
            _gameObject.transform.position = position;
        }

        public void Remove()
        {
            _gameObject.SetActive(false);
            _freeList.Push(_gameObject);
        }
    }
}
