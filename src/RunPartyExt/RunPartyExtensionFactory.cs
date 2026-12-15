using Micros.PosCore.Extensibility;

namespace RunPartyExt
{
    /// <summary>
    /// Entry-point factory discovered by Oracle MICROS Simphony POS (Windows and Android).
    /// </summary>
    public sealed class RunPartyExtensionFactory : IExtensibilityAssemblyFactory
    {
        public ExtensibilityAssemblyBase Create(IExecutionContext context)
        {
            return new RunPartyExtensionApplication(context);
        }

        public void Destroy(ExtensibilityAssemblyBase app)
        {
            // Clean up any unmanaged or long-lived resources if introduced later.
        }
    }
}
