using System;
using System.Configuration;
using Microsoft.AspNet.Identity;
using Microsoft.AspNet.Identity.EntityFramework;
using WarframeUpdate.Models;

namespace WarframeUpdate.App_Start
{
    /// <summary>
    /// Initializes default roles in the application
    /// </summary>
    public static class RoleInitializer
    {
        public static void InitializeRoles()
        {
            try
            {
                using (var context = new ApplicationDbContext())
                {
                    var roleManager = new RoleManager<IdentityRole>(
                        new RoleStore<IdentityRole>(context));

                    // Create roles if they don't exist
                    CreateRoleIfNotExists(roleManager, "SuperAdmin");
                    CreateRoleIfNotExists(roleManager, "Admin");
                    CreateRoleIfNotExists(roleManager, "User");

                    // Create the first admin account, if one is configured
                    CreateConfiguredAdminAccount(context);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError($"Error initializing roles: {ex}");
            }
        }

        private static void CreateRoleIfNotExists(RoleManager<IdentityRole> roleManager, string roleName)
        {
            if (!roleManager.RoleExists(roleName))
            {
                roleManager.Create(new IdentityRole(roleName));
            }
        }

        private static void CreateConfiguredAdminAccount(ApplicationDbContext context)
        {
            var adminEmail = ConfigurationManager.AppSettings["SeedAdminEmail"];
            var adminPassword = ConfigurationManager.AppSettings["SeedAdminPassword"];

            if (string.IsNullOrWhiteSpace(adminEmail) || string.IsNullOrWhiteSpace(adminPassword))
            {
                return;
            }

            var userManager = new UserManager<ApplicationUser>(
                new UserStore<ApplicationUser>(context));

            // Check if admin account already exists
            if (userManager.FindByEmail(adminEmail) == null)
            {
                var adminUser = new ApplicationUser
                {
                    UserName = adminEmail,
                    Email = adminEmail,
                    EmailConfirmed = true // login requires a confirmed email
                };

                var result = userManager.Create(adminUser, adminPassword);

                if (result.Succeeded)
                {
                    // Assign SuperAdmin role
                    userManager.AddToRole(adminUser.Id, "SuperAdmin");
                    userManager.AddToRole(adminUser.Id, "Admin");
                    System.Diagnostics.Debug.WriteLine($"Admin account '{adminEmail}' created successfully.");
                }
                else
                {
                    System.Diagnostics.Trace.TraceError($"Error creating admin account: {string.Join(", ", result.Errors)}");
                }
            }
        }
    }
}