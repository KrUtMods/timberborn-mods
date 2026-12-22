// Timberborn Select & Delete (add-on for Custom Tools)
// License: CC0 1.0 Universal (public domain), see LICENSE

using Bindito.Core;

namespace SelectAndDelete;

[Context("Game")]
sealed class Configurator : IConfigurator {
  public void Configure(IContainerDefinition containerDefinition) {
    LongerDrag.Patch();
    containerDefinition.Bind<SelectAndDeleteTool>().AsSingleton();
    containerDefinition.Bind<CursorDragSelector>().AsSingleton();
    containerDefinition.Bind<SkipDeleteConfirmation>().AsSingleton();
    containerDefinition.Bind<BlueprintPathFix>().AsSingleton();
    containerDefinition.Bind<GroupPanelUpdater>().AsSingleton();
    containerDefinition.Bind<RecoveredGoodsTracker>().AsSingleton();
    containerDefinition.Bind<GroupWorkers>().AsSingleton();
    containerDefinition.Bind<LockedBlueprints>().AsSingleton();
    containerDefinition.Bind<GroupCopyTool>().AsSingleton();
  }
}
