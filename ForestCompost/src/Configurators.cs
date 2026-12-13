using Bindito.Core;
using Timberborn.BlueprintSystem;
using Timberborn.Emptying;
using Timberborn.EntityPanelSystem;
using Timberborn.WorkSystem;
using Timberborn.Workshops;
using Timberborn.Forestry;
using Timberborn.TemplateInstantiation;

namespace ForestCompost
{
    // Fills in the two building blueprints wherever blueprints are loaded.
    // Same contexts as the game's own BlueprintSystemConfigurator (where SpecService lives).
    [Context("MainMenu")]
    [Context("Game")]
    public class CompostBlueprintConfigurator : Configurator
    {
        protected override void Configure()
        {
            MultiBind<IBlueprintModifierProvider>().To<CompostBlueprintProvider>().AsSingleton();
        }
    }

    [Context("Game")]
    public class CompostGameConfigurator : Configurator
    {
        protected override void Configure()
        {
            Bind<CompostTarget>().AsTransient();
            Bind<ForesterCompost>().AsTransient();
            Bind<FertilizeBehavior>().AsTransient();
            Bind<ForesterCompostInventoryInitializer>().AsSingleton();
            Bind<CompostGrowthService>().AsSingleton();
            Bind<CompostUnlock>().AsSingleton();
            Bind<CompostOverlay>().AsSingleton();
            Bind<ForesterCompostFragment>().AsSingleton();
            Bind<CompostTargetFragment>().AsSingleton();
            MultiBind<EntityPanelModule>().ToProvider<CompostTargetPanelModuleProvider>().AsSingleton();
            MultiBind<EntityPanelModule>().ToProvider<ForesterCompostPanelModuleProvider>().AsSingleton();
            MultiBind<TemplateModule>().ToProvider<CompostTemplateModuleProvider>().AsSingleton();
        }
    }

    public class CompostTemplateModuleProvider : IProvider<TemplateModule>
    {
        private readonly ForesterCompostInventoryInitializer _inventoryInitializer;

        public CompostTemplateModuleProvider(ForesterCompostInventoryInitializer inventoryInitializer)
        {
            _inventoryInitializer = inventoryInitializer;
        }

        public TemplateModule Get()
        {
            TemplateModule.Builder builder = new TemplateModule.Builder();
            builder.AddDecorator<TreeComponent, CompostTarget>();
            builder.AddDecorator<BushSpec, CompostTarget>();
            // The forester's compost store, filled by haulers like a workshop's input.
            builder.AddDecorator<ForesterCompostSpec, ForesterCompost>();
            builder.AddDedicatedDecorator(_inventoryInitializer);
            builder.AddDecorator<ForesterCompost, Emptiable>();
            builder.AddDecorator<ForesterCompost, FillInputWorkplaceBehavior>();
            builder.AddDecorator<ForesterCompost, FillInputHaulBehaviorProvider>();
            // Every worker can fertilize; only foresters with a compost store ever start it.
            builder.AddDecorator<Worker, FertilizeBehavior>();
            return builder.Build();
        }
    }
}
