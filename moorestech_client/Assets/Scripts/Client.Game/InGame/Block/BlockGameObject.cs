using System;
using System.Collections.Generic;
using System.Linq;
using Client.Common;
using Client.Game.Common;
using Client.Game.InGame.Block.Interact;
using Client.Game.InGame.Block.Preview;
using Client.Game.InGame.Block.Preview.PlacementFrame;
using Client.Game.InGame.BlockSystem.StateProcessor;
using Client.Game.InGame.Context;
using Client.Game.InGame.Map.NearestSearch;
using Core.Master;
using Core.Master.Validator.Block.Screen;
using Cysharp.Threading.Tasks;
using Game.Block.Interface;
using Mooresmaster.Model.BlocksModule;
using Server.Event.EventReceive;
using UniRx;
using UnityEngine;
using UnityEngine.VFX;
namespace Client.Game.InGame.Block
{
    public class BlockGameObject : MonoBehaviour, INearestSearchTarget
    {
        internal BlockGameObjectChild DeleteTarget { get; private set; }
        public BlockId BlockId { get; private set; }
        public BlockInstanceId BlockInstanceId { get; private set; }
        public BlockMasterElement BlockMasterElement { get; private set; }
        public BlockPositionInfo BlockPosInfo { get; private set; }
        public List<IBlockStateChangeProcessor> BlockStateChangeProcessors { get; private set; } = new();
        // 最近傍索引の墓標。撤去済みのブロックを木の組み直し無しに候補から外す
        // Tombstone for the nearest index; a removed block leaves the candidates without rebuilding the tree
        public bool IsSearchable { get; private set; } = true;
        // 開けないブロックはnull。子のレイ案内が毎フレーム引くのでInitializeで一度だけ解決する
        // Null on a non-openable block; the children's ray marker reads it every frame, so it is resolved once in Initialize
        public BlockInteractable Interactable { get; private set; }
        public IObservable<BlockGameObject> OnFinishedPlaceAnimation => _onFinishedPlaceAnimation;
        private readonly Subject<BlockGameObject> _onFinishedPlaceAnimation = new();
        // 状態受信直後に発火
        // Fires right after a state arrives
        public IObservable<BlockStateMessagePack> OnBlockStateChanged => _onBlockStateChanged;
        private readonly Subject<BlockStateMessagePack> _onBlockStateChanged = new();
        private RendererShaderAnimation _rendererShaderAnimation;
        private RendererMaterialReplacerController _rendererMaterialReplacerController;
        private List<VisualEffect> _visualEffects = new();
        private BlockPreviewOnlyObjectsView _previewOnlyObjectsView;
        public bool IsPlayingPlaceAnimation { get; private set; }
        private readonly HeldBlockState _heldBlockState = new();
        private bool _isShaderAnimating;
        // 索引の構築時に1度だけ読まれる座標。ブロックは動かないので設置位置をそのまま返す
        // The position read once when the index is built; blocks never move, so the placed position is returned as is
        public Vector3 GetIndexPosition()
        {
            return transform.position;
        }
        public void MarkUnsearchable()
        {
            IsSearchable = false;
        }
        public void Initialize(BlockMasterElement blockMasterElement, BlockPositionInfo posInfo, BlockInstanceId blockInstanceId)
        {
            BlockPosInfo = posInfo;
            _heldBlockState.SetPosition(posInfo.OriginalPos);
            BlockId = MasterHolder.BlockMaster.GetBlockId(blockMasterElement.BlockGuid);
            BlockInstanceId = blockInstanceId;
            BlockMasterElement = blockMasterElement;
            BlockStateChangeProcessors = gameObject.GetComponentsInChildren<IBlockStateChangeProcessor>().ToList();
            _visualEffects = gameObject.GetComponentsInChildren<VisualEffect>(true).ToList();
            _rendererShaderAnimation = gameObject.AddComponent<RendererShaderAnimation>();
            _rendererMaterialReplacerController = new RendererMaterialReplacerController(gameObject);
            // 子供のBlockGameObjectChildを初期化（非アクティブな子も後から有効化され得るため対象に含める）
            // Initialize child BlockGameObjectChild components (include inactive ones that may be activated later)
            DeleteTarget = null;
            foreach (var child in gameObject.GetComponentsInChildren<BlockGameObjectChild>(true))
            {
                child.Init(this);
                DeleteTarget ??= child;
            }
            // None以外は操作可能
            // Enable interaction for non-None screens.
            if (BlockScreens.IsOpenable(blockMasterElement))
            {
                Interactable = gameObject.AddComponent<BlockInteractable>();
                Interactable.Initialize(this);
            }

            // IBlockGameObjectInnerComponentおよび、継承しているBlockStateChangeProcessorsの初期化
            // Initialize IBlockGameObjectInnerComponent and inherited BlockStateChangeProcessors
            foreach (var state in gameObject.GetComponentsInChildren<IBlockGameObjectInnerComponent>()) state.Initialize(this);
            // プレビュー限定オブジェクトをオフに
            // Turn off preview-only object
            _previewOnlyObjectsView = new BlockPreviewOnlyObjectsView(BlockPreviewOnlyObjects.Initialize(gameObject, BlockId, false));
            // 枠の辺は描画指示が来た時だけプールから借りる
            // Frame edges are rented from the pool only on a render instruction
            _previewOnlyObjectsView.Add(new BlockPreviewEdgeFrameLease(this));

            // 初期状態を要求。返答はtick末尾の束で届く
            // Ask the server for the initial block state; the reply arrives via BlockStateEventHandler in the tick-end bundle
            RequestInitialBlockState();
            #region Internal

            void RequestInitialBlockState()
            {
                ClientContext.VanillaApi.SendOnly.RequestBlockState(BlockPosInfo.OriginalPos);
            }
            #endregion
        }
        public async UniTask PlayPlaceAnimation()
        {
            _isShaderAnimating = true;
            IsPlayingPlaceAnimation = true;
            SetVfxActive(false);
            // VFX と完了通知は設置演出が完走した場合だけ戻す
            // Restore VFX and notify listeners only after placement animation completes
            if (await _rendererShaderAnimation.PlaceAnimation().SuppressCancellationThrow()) return;
            _isShaderAnimating = false;
            IsPlayingPlaceAnimation = false;
            SetVfxActive(true);
            _onFinishedPlaceAnimation.OnNext(this);
        }
        public void SetRemovePreviewing()
        {
            if (_isShaderAnimating) return;
            var placePreviewMaterial = MaterialConst.GetPreviewPlaceBlockMaterial();
            _rendererMaterialReplacerController.CopyAndSetMaterial(placePreviewMaterial);
            _rendererMaterialReplacerController.SetColor(MaterialConst.PreviewColorPropertyName ,MaterialConst.NotPlaceableColor);
        }
        public void ResetMaterial()
        {
            if (_isShaderAnimating) return;
            _rendererMaterialReplacerController.ResetMaterial();
        }
        internal void SetPreviewOnlyObjectsDisplay(PreviewOnlyObjectsDisplay display)
        {
            _previewOnlyObjectsView.SetDisplay(display);
        }
        internal void SetPreviewOnlyObjectsWithinPlayerRadius(bool withinPlayerRadius)
        {
            _previewOnlyObjectsView.SetWithinPlayerRadius(withinPlayerRadius);
        }
        internal async UniTask DestroyBlock(bool playRemoveAnimation)
        {
            // 撤去・置換へ切り替えた瞬間から旧演出の書き込みを止める
            // Stop placement from writing as soon as removal or replacement starts
            _isShaderAnimating = true;
            IsPlayingPlaceAnimation = false;
            _rendererShaderAnimation.CancelAnimation();
            if (playRemoveAnimation)
            {
                SetVfxActive(false);
                if (await _rendererShaderAnimation.RemoveAnimation().SuppressCancellationThrow()) return;
            }
            Destroy(gameObject);
        }
        // 届いた項目を保持している状態へ項目単位で上書きし、上書き後の全体を全プロセッサへ渡す。例外は隔離しない（ADR 0091）
        // Overwrites the held state item by item with the arrived items, then passes the merged whole to every processor; exceptions are not isolated here (ADR 0091)
        internal void ApplyBlockState(BlockStateMessagePack state)
        {
            if (!_heldBlockState.TryMerge(state)) return;

            // 全項目を1回受け取るまでは状態処理を呼ばない(変わった項目だけが先に届いても、項目の欠けた状態を渡さない)
            // No state processor runs until one full state has arrived (items-only arrivals must not hand processors a state with items missing)
            // silent-ok: 全項目は表示物の生成時に必ず要求してある(Initialize の RequestBlockState)ので、その返答で呼び始める / 録画テストの電線・チェーンの表示で気づく
            if (_heldBlockState.HasReceivedFull)
            {
                foreach (var processor in BlockStateChangeProcessors)
                {
                    using (BlockStateProfilerMarkers.ForProcessor(processor).Auto()) processor.OnChangeState(_heldBlockState.State);
                }
            }

            _onBlockStateChanged.OnNext(_heldBlockState.State);
        }
        public void BeginOpenScreenState() => _heldBlockState.BeginOpenScreen();
        public void EndOpenScreenState() => _heldBlockState.EndOpenScreen();
        public TBlockState GetStateDetail<TBlockState>(string stateKey)
        {
            return _heldBlockState.State.GetStateDetail<TBlockState>(stateKey);
        }
        private void SetVfxActive(bool isActive)
        {
            foreach (var vfx in _visualEffects) vfx.gameObject.SetActive(isActive);
        }
    }
}
