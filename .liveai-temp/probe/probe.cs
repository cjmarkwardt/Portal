#:sdk Microsoft.NET.Sdk.Web
#:property PublishAot=false
using System.Reflection;
using Microsoft.AspNetCore.Identity;
foreach (Type t in new[] { typeof(IPasskeyHandler<>), typeof(PasskeyHandler<>), typeof(IdentityPasskeyOptions), typeof(PasskeyCreationOptionsResult), typeof(PasskeyRequestOptionsResult), typeof(PasskeyAttestationContext), typeof(PasskeyAssertionContext), typeof(PasskeyAttestationResult), typeof(PasskeyAssertionResult<>), typeof(PasskeyUserEntity), typeof(UserPasskeyInfo), typeof(PasskeyOriginValidationContext), typeof(IUserPasskeyStore<>) })
{
    Console.WriteLine($"== {t.FullName} [{t.Assembly.GetName().Name}] {string.Join(",", t.GetCustomAttributesData().Select(a => a.AttributeType.Name))}");
    foreach (var m in t.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
    {
        if (m is MethodInfo mi && mi.IsSpecialName) continue;
        Console.WriteLine($"  {m.MemberType}: {m}");
    }
}
