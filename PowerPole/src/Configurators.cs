using Bindito.Core;
using Timberborn.BlueprintSystem;
using Timberborn.EntityPanelSystem;
using Timberborn.TemplateInstantiation;
using Timberborn.WorkSystem;

namespace PowerPole
{
    // Same contexts as the game's BlueprintSystemConfigurator (where SpecService lives).
    [Context("MainMenu")]
    [Context("Game")]
    public class PowerPoleBlueprintConfigurator : Configurator
    {
        protected override void Configure()
        {
            MultiBind<IBlueprintModifierProvider>().To<PowerPoleBlueprintProvider>().AsSingleton();
        }
    }

    [Context("Game")]
    public class PowerPoleGameConfigurator : Configurator
    {
        protected override void Configure()
        {
            Bind<PowerPole>().AsTransient();
            Bind<Electrifiable>().AsTransient();
            Bind<PowerPoleRoadHighlighter>().AsTransient();
            Bind<PowerPolePreviewHighlighter>().AsTransient();
            Bind<PowerPoleRangeDrawer>().AsSingleton();
            Bind<PowerPoleRangeOverlay>().AsSingleton();
            Bind<PowerPrioritySwitch>().AsTransient();
            Bind<PowerPrioritySwitchRegistry>().AsSingleton();
            Bind<PowerPrioritySwitchFragment>().AsSingleton();
            MultiBind<EntityPanelModule>().ToProvider<PowerPrioritySwitchPanelModuleProvider>().AsSingleton();
            Bind<ElectrifiableFragment>().AsSingleton();
            Bind<PowerPoleFragment>().AsSingleton();
            MultiBind<EntityPanelModule>().ToProvider<PowerPolePanelModuleProvider>().AsSingleton();
            MultiBind<EntityPanelModule>().ToProvider<ElectrifiablePanelModuleProvider>().AsSingleton();
            MultiBind<TemplateModule>().ToProvider(ProvideTemplateModule).AsSingleton();
        }

        private static TemplateModule ProvideTemplateModule()
        {
            TemplateModule.Builder builder = new TemplateModule.Builder();
            builder.AddDecorator<PowerPoleSpec, PowerPole>();
            builder.AddDecorator<PowerPole, PowerPoleRoadHighlighter>();
            builder.AddDecorator<PowerPole, PowerPolePreviewHighlighter>();
            builder.AddDecorator<Workplace, Electrifiable>();
            builder.AddDecorator<PowerPrioritySwitchSpec, PowerPrioritySwitch>();
            return builder.Build();
        }
    }
}
