using System.Collections.Generic;
using Client.Game.InGame.UI.UIState.State;

namespace Client.Game.InGame.UI.UIState
{
    public class UIStateDictionary
    {
        private readonly Dictionary<UIStateEnum, IUIState> _stateDictionary = new();
        
        public UIStateDictionary(
            GameScreenState gameScreenState,
            PlayerInventoryState playerInventoryState,
            SubInventoryState subInventoryState,
            PauseMenuState pauseMenuState,
            DeleteObjectState deleteObjectState,
            SkitState skitState,
            PlaceBlockState placeBlockState,
            ChallengeListState challengeListState,
            ResearchTreeState researchTreeState,
            DebugBlockInfoState debugBlockInfoState,
            TrainHUDScreenState trainHUDScreenState,
            BuildMenuState buildMenuState,
            ProductionPlannerState productionPlannerState)
        {
            _stateDictionary.Add(UIStateEnum.GameScreen, gameScreenState);
            _stateDictionary.Add(UIStateEnum.PlayerInventory, playerInventoryState);
            _stateDictionary.Add(UIStateEnum.SubInventory, subInventoryState);
            _stateDictionary.Add(UIStateEnum.PauseMenu, pauseMenuState);
            _stateDictionary.Add(UIStateEnum.DeleteBar, deleteObjectState);
            _stateDictionary.Add(UIStateEnum.Story, skitState);
            _stateDictionary.Add(UIStateEnum.PlaceBlock, placeBlockState);
            _stateDictionary.Add(UIStateEnum.ChallengeList, challengeListState);
            _stateDictionary.Add(UIStateEnum.ResearchTree, researchTreeState);
            _stateDictionary.Add(UIStateEnum.Debug, debugBlockInfoState);
            _stateDictionary.Add(UIStateEnum.TrainHUDScreen, trainHUDScreenState);
            _stateDictionary.Add(UIStateEnum.BuildMenu, buildMenuState);
            _stateDictionary.Add(UIStateEnum.ProductionPlanner, productionPlannerState);
        }
        
        public IUIState GetState(UIStateEnum state)
        {
            return _stateDictionary[state];
        }
    }
}
