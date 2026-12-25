using Microsoft.AspNetCore.Mvc.ModelBinding;
using VontaGenta.Controllers;

namespace VontaGenta.Tests
{
    public class ModelStateExtensionsTests
    {
        [Fact]
        public void AnErrorForAFieldThatIsNotInTheFormIsShownForTheWholeForm()
        {
            var modelState = new ModelStateDictionary();
            modelState.SetModelValue("Name", "", "");

            modelState.AddValidationErrors([new("Name", "A name must be set."), new("AppUserID", "An owner must be set.")]);

            Assert.Equal("A name must be set.", Assert.Single(modelState["Name"]!.Errors).ErrorMessage);
            Assert.Equal("An owner must be set.", Assert.Single(modelState[""]!.Errors).ErrorMessage);
            Assert.False(modelState.ContainsKey("AppUserID"));
        }
    }
}
