using System;
using System.Linq;
using Client.Common;
using Client.Game.InGame.Block;
using Client.Game.InGame.Block.Preview;
using Client.Game.InGame.BlockSystem.PlaceSystem.Common.PreviewObject;
using Core.Master;
using Mooresmaster.Model.BlocksModule;
using Server.Protocol.PacketResponse;
using UnityEngine;
using UnityEngine.VFX;

namespace Client.Game.InGame.BlockSystem.PlaceSystem.Common.PreviewController
{
    public class BlockPreviewObject : MonoBehaviour
    {
        public BlockMasterElement BlockMasterElement { get; private set; }
        
        private RendererMaterialReplacerController _rendererMaterialReplacerController;
        private bool _hasAppliedPlaceableColor;
        private bool _appliedPlaceable;
        private IBlockPreviewStateProcessor[] _blockPreviewStateProcessors;
        
        public void Initialize(BlockId blockId)
        {
            BlockMasterElement = MasterHolder.BlockMaster.GetBlockMaster(blockId);
            
            var placeMaterial = MaterialConst.GetPreviewPlaceBlockMaterial();
            _rendererMaterialReplacerController = new RendererMaterialReplacerController(gameObject);
            _rendererMaterialReplacerController.CopyAndSetMaterial(placeMaterial);
            
            _blockPreviewStateProcessors = GetComponentsInChildren<IBlockPreviewStateProcessor>(true);
            
            SetPlaceableColor(true);
            
            var visualEffects = GetComponentsInChildren<VisualEffect>(false);
            foreach (var visualEffect in visualEffects) visualEffect.gameObject.SetActive(false);
            
            // プレビュー限定オブジェクトをオンに
            // Turn on preview-only object
            BlockPreviewOnlyObjects.Initialize(gameObject, blockId, true);
        }
        
        public void SetPreviewStateDetail(PlaceInfo placeInfo)
        {
            foreach (var processor in _blockPreviewStateProcessors)
            {
                try
                {
                    processor.SetPreviewStateDetail(placeInfo);
                }
                catch (Exception e)
                {
                    Debug.LogError($"BlockPreviewObject SetPreviewStateDetail Error: {e.Message} \n {e.StackTrace}");
                }
            }
        }
        
        public void SetPlaceableColor(bool isPlaceable)
        {
            // 色は毎フレーム同じ値で届くため、変わった時だけ全レンダラーのマテリアルへ書く
            // The color arrives every frame with the same value, so write to every renderer's material only on change
            if (_hasAppliedPlaceableColor && _appliedPlaceable == isPlaceable) return;
            _hasAppliedPlaceableColor = true;
            _appliedPlaceable = isPlaceable;
            var color = isPlaceable ? MaterialConst.PlaceableColor : MaterialConst.NotPlaceableColor;
            _rendererMaterialReplacerController.SetColor(MaterialConst.PreviewColorPropertyName, color);
        }
        
        public void SetActive(bool active)
        {
            gameObject.SetActive(active);
        }
        
        public void SetTransform(Vector3 pos, Quaternion rotation)
        {
            // 毎フレーム同じ位置で届くため、変わった時だけ書く（書くと子の全Transformへ変更が伝わる）
            // Arrives every frame at the same pose, so write only on change (a write propagates to every child transform)
            transform.GetPositionAndRotation(out var currentPosition, out var currentRotation);
            if (currentPosition == pos && currentRotation == rotation) return;
            transform.SetPositionAndRotation(pos, rotation);
        }
        
        public void Destroy()
        {
            _rendererMaterialReplacerController.DestroyMaterial();
            Destroy(gameObject);
        }
    }
}
