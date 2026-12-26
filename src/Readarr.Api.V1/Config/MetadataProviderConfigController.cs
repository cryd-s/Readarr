using FluentValidation;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MetadataSource;
using Readarr.Http;

namespace Readarr.Api.V1.Config
{
    [V1ApiController("config/metadataprovider")]
    public class MetadataProviderConfigController : ConfigController<MetadataProviderConfigResource>
    {
        public MetadataProviderConfigController(IConfigService configService)
            : base(configService)
        {
            SharedValidator.RuleFor(c => c.HardcoverApiToken)
                .NotEmpty()
                .When(c => c.MetadataProvider == MetadataProviderType.Hardcover)
                .WithMessage("An API token is required to use Hardcover");
        }

        protected override MetadataProviderConfigResource ToResource(IConfigService model)
        {
            return MetadataProviderConfigResourceMapper.ToResource(model);
        }
    }
}
