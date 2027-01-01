using System;
using System.Linq;
using System.Threading.Tasks;
using AgileConfig.Server.IService;
using AgileConfig.Server.Snapshot;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;

namespace AgileConfig.Server.Apisite.Models.Binders;

public class EnvQueryStringBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        if (bindingContext == null) throw new ArgumentNullException(nameof(bindingContext));

        // Before the database is initialized only the snapshot knows the environments.
        var environments = ISettingService.EnvironmentList ??
                           bindingContext.HttpContext.RequestServices.GetService<INodeSnapshotStore>()?.Current
                               ?.Environments;
        var instance = new EnvString
        {
            Value = environments?.FirstOrDefault()
        };

        var modelName = bindingContext.ModelName;
        var valueProviderResult = bindingContext.ValueProvider.GetValue(modelName);

        if (valueProviderResult == ValueProviderResult.None)
        {
            bindingContext.Result = ModelBindingResult.Success(instance);
            return Task.CompletedTask;
        }

        bindingContext.ModelState.SetModelValue(modelName, valueProviderResult);

        var value = valueProviderResult.FirstValue;
        if (!string.IsNullOrEmpty(value)) instance.Value = value;

        bindingContext.Result = ModelBindingResult.Success(instance);
        return Task.CompletedTask;
    }
}