using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Hospital.Core.Models;
using Microsoft.AspNetCore.Identity;

namespace Hospital.Core.Basic
{
    public static class Permission
    {
        public static List<string> GetPermissionsList(string module)
        {
            return new List<string>()
        {
            $"Permission.{module}.View",
            $"Permission.{module}.Create",
            $"Permission.{module}.Edit",
            $"Permission.{module}.Delete"
        };
        }

        public static Task<List<string>> GetAllPermissions(RoleManager<ApplicationRole> roleManager)
        {
            var allPermissions = new List<string>();
            var modules = Enum.GetNames<Moduls>();

            foreach (var module in modules)
            {
                allPermissions.AddRange(GetPermissionsList(module));
            }
            return Task.FromResult(allPermissions);
        }
    }
}
