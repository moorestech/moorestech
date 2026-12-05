using Client.Game.InGame.Block;
using Server.Event.EventReceive;
using UnityEngine;

namespace Client.Game.InGame.BlockSystem.StateProcessor
{
    public class GearBeltConveyorStateChangeProcessor : MonoBehaviour, IBlockStateChangeProcessor
    {
        [SerializeField] private MeshRenderer meshRenderer;
        [SerializeField] private float speed = 1;

        public void Initialize(BlockGameObject blockGameObject) { }

        // ベルト面の動きはベルトの複製が決めるので、ブロック状態からは何も読まない
        // The belt surface is driven by the belt replica, so nothing is read from the block state
        public void OnChangeState(BlockStateMessagePack blockState) { }
    }
}
