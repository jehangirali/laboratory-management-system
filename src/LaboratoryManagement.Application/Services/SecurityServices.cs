using System.Security.Cryptography;
using LaboratoryManagement.Application.Common;
using LaboratoryManagement.Application.Interfaces;
using LaboratoryManagement.Domain;
using LaboratoryManagement.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace LaboratoryManagement.Application.Services;

public sealed class CurrentUser : ICurrentUser
{
    private HashSet<string> _permissions = new(StringComparer.OrdinalIgnoreCase);
    private List<string> _roles = new();

    public bool IsAuthenticated { get; private set; }
    public int UserId { get; private set; }
    public string Username { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    public string? Designation { get; private set; }
    public string? SignatureText { get; private set; }
    public IReadOnlyCollection<string> Roles => _roles;

    public bool Has(string permission) => IsAuthenticated && _permissions.Contains(permission);

    public void Require(string permission)
    {
        if (!Has(permission)) throw new PermissionDeniedException(permission);
    }

    public void Set(int userId, string username, string fullName, string? designation, string? signature,
                    IEnumerable<string> roles, IEnumerable<string> permissions)
    {
        UserId = userId; Username = username; FullName = fullName; Designation = designation; SignatureText = signature;
        _roles = roles.ToList();
        _permissions = new HashSet<string>(permissions, StringComparer.OrdinalIgnoreCase);
        IsAuthenticated = true;
    }

    public void Clear()
    {
        IsAuthenticated = false; UserId = 0; Username = FullName = string.Empty; Designation = SignatureText = null;
        _roles = new(); _permissions = new(StringComparer.OrdinalIgnoreCase);
    }
}

/// <summary>PBKDF2-HMAC-SHA256 with per-password random salt. Format: v1.iterations.salt.hash (base64).</summary>
public sealed class PasswordHasher : IPasswordHasher
{
    private const int Iterations = 210_000;
    private const int SaltSize = 16;
    private const int KeySize = 32;

    public string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, KeySize);
        return $"v1.{Iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(key)}";
    }

    public bool Verify(string password, string hash)
    {
        try
        {
            var parts = hash.Split('.');
            if (parts.Length != 4 || parts[0] != "v1") return false;
            var iterations = int.Parse(parts[1]);
            var salt = Convert.FromBase64String(parts[2]);
            var expected = Convert.FromBase64String(parts[3]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch { return false; }
    }
}

public sealed class SettingsService
{
    private readonly IAppDbContextFactory _factory;
    private readonly ICurrentUser _user;
    private Dictionary<string, string> _cache = new();
    private bool _fullWorkflow;

    public SettingsService(IAppDbContextFactory factory, ICurrentUser user)
    { _factory = factory; _user = user; }

    public bool FullWorkflow => _fullWorkflow;

    public async Task RefreshAsync(bool refreshWorkflow = true)
    {
        await using var db = _factory.Create();
        _cache = await db.AppSettings.AsNoTracking().ToDictionaryAsync(s => s.Key, s => s.Value);
        if (refreshWorkflow) _fullWorkflow = GetBool(SettingKeys.FullWorkflowEnabled, false);
    }

    public string Get(string key, string fallback = "") => _cache.TryGetValue(key, out var v) ? v : fallback;
    public bool GetBool(string key, bool fallback = false)
        => _cache.TryGetValue(key, out var v) ? bool.TryParse(v, out var b) && b : fallback;
    public int GetInt(string key, int fallback = 0)
        => _cache.TryGetValue(key, out var v) && int.TryParse(v, out var i) ? i : fallback;
    public double GetDouble(string key, double fallback = 0)
        => _cache.TryGetValue(key, out var v) && double.TryParse(v, System.Globalization.NumberStyles.Float,
               System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : fallback;

    public async Task<List<AppSetting>> GetAllAsync()
    {
        await using var db = _factory.Create();
        return await db.AppSettings.AsNoTracking().OrderBy(s => s.Group).ThenBy(s => s.Key).ToListAsync();
    }

    public async Task SaveAsync(IEnumerable<AppSetting> changed)
    {
        _user.Require(Permissions.SettingsManage);
        await using var db = _factory.Create();
        var all = await db.AppSettings.ToDictionaryAsync(s => s.Key);
        foreach (var s in changed)
        {
            if (!all.TryGetValue(s.Key, out var existing)) continue;
            if (existing.Value == s.Value) continue;
            existing.Value = s.Value;
        }
        await db.SaveChangesAsync();
        await RefreshAsync(refreshWorkflow: false);
    }

    public async Task SetInternalAsync(string key, string value)
    {
        await using var db = _factory.Create();
        var s = await db.AppSettings.FirstOrDefaultAsync(x => x.Key == key);
        if (s == null) return;
        s.Value = value;
        await db.SaveChangesAsync();
        _cache[key] = value;
        if (key == SettingKeys.FullWorkflowEnabled) _fullWorkflow = bool.TryParse(value, out var enabled) && enabled;
    }
}

public sealed class AuthService
{
    private readonly IAppDbContextFactory _factory;
    private readonly ICurrentUser _current;
    private readonly IPasswordHasher _hasher;
    private readonly SettingsService _settings;

    public AuthService(IAppDbContextFactory factory, ICurrentUser current, IPasswordHasher hasher,
                       SettingsService settings)
    { _factory = factory; _current = current; _hasher = hasher; _settings = settings; }

    public async Task<bool> InitialUserExistsAsync()
    {
        await using var db = _factory.Create();
        return await db.Users.AnyAsync();
    }

    public static string? ValidatePassword(string? password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < 8) return "Password must be at least 8 characters.";
        if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit)) return "Password must contain letters and digits.";
        return null;
    }

    public async Task CreateFirstUserAsync(
        string username,
        string fullName,
        string password,
        string roleName,
        string laboratoryName,
        string address,
        string email,
        string phone)
    {
        if (await InitialUserExistsAsync()) throw new BusinessRuleException("An initial user already exists.");
        if (string.IsNullOrWhiteSpace(username) ||
            string.IsNullOrWhiteSpace(fullName) ||
            string.IsNullOrWhiteSpace(roleName) ||
            string.IsNullOrWhiteSpace(laboratoryName) ||
            string.IsNullOrWhiteSpace(address) ||
            string.IsNullOrWhiteSpace(email) ||
            string.IsNullOrWhiteSpace(phone))
            throw new BusinessRuleException("Username, full name, role, laboratory name, address, email and phone are required.");
        roleName = roleName.Trim();
        if (roleName.Length > 100) throw new BusinessRuleException("Role name cannot exceed 100 characters.");
        var pwError = ValidatePassword(password);
        if (pwError != null) throw new BusinessRuleException(pwError);

        await using var db = _factory.Create();
        var roles = await db.Roles.Include(r => r.RolePermissions).ToListAsync();
        var role = roles.FirstOrDefault(r => string.Equals(r.Name, roleName, StringComparison.OrdinalIgnoreCase));
        if (role == null)
        {
            var labOwner = roles.FirstOrDefault(r => r.Name == SystemRoles.LabOwner)
                ?? throw new InvalidOperationException("The LabOwner role has not been seeded.");
            role = new Role
            {
                Name = roleName,
                Description = "Created during first-time setup",
                RolePermissions = labOwner.RolePermissions
                    .Select(rp => new RolePermission { PermissionId = rp.PermissionId }).ToList()
            };
            db.Roles.Add(role);
        }
        var user = new User
        {
            Username = username.Trim(),
            FullName = fullName.Trim(),
            PasswordHash = _hasher.Hash(password),
            Designation = role.Name,
            IsActive = true
        };
        user.UserRoles.Add(new UserRole { Role = role });
        var labSettings = await db.AppSettings
            .Where(s => s.Key == SettingKeys.LabName ||
                        s.Key == SettingKeys.LabAddress ||
                        s.Key == SettingKeys.LabEmail ||
                        s.Key == SettingKeys.LabPhone ||
                        s.Key == SettingKeys.LabIsActive ||
                        s.Key == SettingKeys.ReportAuthorisedName ||
                        s.Key == SettingKeys.ReportSignature)
            .ToDictionaryAsync(s => s.Key);
        labSettings[SettingKeys.LabName].Value = laboratoryName.Trim();
        labSettings[SettingKeys.LabAddress].Value = address.Trim();
        labSettings[SettingKeys.LabEmail].Value = email.Trim();
        labSettings[SettingKeys.LabPhone].Value = phone.Trim();
        labSettings[SettingKeys.LabIsActive].Value = "false";
        labSettings[SettingKeys.ReportAuthorisedName].Value = fullName.Trim();
        labSettings[SettingKeys.ReportSignature].Value = fullName.Trim();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        await _settings.RefreshAsync(refreshWorkflow: false);
    }

    public async Task<(bool Success, string Message)> LoginAsync(string username, string password)
    {
        await using var db = _factory.Create();
        var uname = (username ?? "").Trim();
        var user = await db.Users.Include(u => u.UserRoles).ThenInclude(ur => ur.Role)
            .FirstOrDefaultAsync(u => u.Username == uname);

        if (user == null || !_hasher.Verify(password ?? "", user.PasswordHash))
        {
            return (false, "Invalid username or password.");
        }
        if (!user.IsActive)
        {
            return (false, "This account is disabled. Please contact an administrator.");
        }

        var roleIds = user.UserRoles.Select(ur => ur.RoleId).ToList();
        var perms = await db.RolePermissions.Where(rp => roleIds.Contains(rp.RoleId))
            .Select(rp => rp.Permission.Code).Distinct().ToListAsync();

        _current.Set(user.Id, user.Username, user.FullName, user.Designation, user.SignatureText,
                     user.UserRoles.Select(ur => ur.Role.Name), perms);
        await _settings.RefreshAsync();
        return (true, user.MustChangePassword ? "MUSTCHANGE" : "OK");
    }

    public Task LogoutAsync()
    {
        if (!_current.IsAuthenticated) return Task.CompletedTask;
        _current.Clear();
        return Task.CompletedTask;
    }

    public async Task ChangeOwnPasswordAsync(string currentPassword, string newPassword)
    {
        if (!_current.IsAuthenticated) throw new PermissionDeniedException("login");
        var pwError = ValidatePassword(newPassword);
        if (pwError != null) throw new BusinessRuleException(pwError);
        await using var db = _factory.Create();
        var user = await db.Users.FirstAsync(u => u.Id == _current.UserId);
        if (!_hasher.Verify(currentPassword ?? "", user.PasswordHash))
            throw new BusinessRuleException("Current password is incorrect.");
        user.PasswordHash = _hasher.Hash(newPassword);
        user.MustChangePassword = false;
        await db.SaveChangesAsync();
    }
}

public sealed class UserEditDto
{
    public int? Id { get; set; }
    public string Username { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? Designation { get; set; }
    public string? SignatureText { get; set; }
    public bool IsActive { get; set; } = true;
    public string? NewPassword { get; set; }
    public List<int> RoleIds { get; set; } = new();
}

public sealed class UserService
{
    private readonly IAppDbContextFactory _factory;
    private readonly ICurrentUser _user;
    private readonly IPasswordHasher _hasher;

    public UserService(IAppDbContextFactory factory, ICurrentUser user, IPasswordHasher hasher)
    { _factory = factory; _user = user; _hasher = hasher; }

    public async Task<List<User>> GetUsersAsync()
    {
        _user.Require(Permissions.UsersManage);
        await using var db = _factory.Create();
        return await db.Users.AsNoTracking().Include(u => u.UserRoles).ThenInclude(ur => ur.Role)
            .OrderBy(u => u.Username).ToListAsync();
    }

    public async Task<List<Role>> GetRolesAsync()
    {
        await using var db = _factory.Create();
        return await db.Roles.AsNoTracking().OrderBy(r => r.Name).ToListAsync();
    }

    public async Task<UserEditDto> GetAsync(int id)
    {
        _user.Require(Permissions.UsersManage);
        await using var db = _factory.Create();
        var u = await db.Users.AsNoTracking().Include(x => x.UserRoles).FirstAsync(x => x.Id == id);
        return new UserEditDto
        {
            Id = u.Id, Username = u.Username, FullName = u.FullName, Designation = u.Designation,
            SignatureText = u.SignatureText, IsActive = u.IsActive, RoleIds = u.UserRoles.Select(r => r.RoleId).ToList()
        };
    }

    public async Task SaveAsync(UserEditDto dto)
    {
        _user.Require(Permissions.UsersManage);
        if (string.IsNullOrWhiteSpace(dto.Username) || string.IsNullOrWhiteSpace(dto.FullName))
            throw new BusinessRuleException("Username and full name are required.");
        if (dto.RoleIds.Count == 0) throw new BusinessRuleException("Assign at least one role.");

        await using var db = _factory.Create();
        var uname = dto.Username.Trim();
        if (await db.Users.AnyAsync(u => u.Username == uname && u.Id != (dto.Id ?? 0)))
            throw new BusinessRuleException("This username is already in use.");

        User user;
        if (dto.Id is null)
        {
            var pwError = AuthService.ValidatePassword(dto.NewPassword);
            if (pwError != null) throw new BusinessRuleException(pwError);
            user = new User { Username = uname, PasswordHash = _hasher.Hash(dto.NewPassword!), MustChangePassword = true };
            db.Users.Add(user);
        }
        else
        {
            user = await db.Users.Include(u => u.UserRoles).FirstAsync(u => u.Id == dto.Id);
            if (!string.IsNullOrEmpty(dto.NewPassword))
            {
                var pwError = AuthService.ValidatePassword(dto.NewPassword);
                if (pwError != null) throw new BusinessRuleException(pwError);
                user.PasswordHash = _hasher.Hash(dto.NewPassword);
                user.MustChangePassword = true;
            }
        }

        // Never allow the last active administrator to be removed or deactivated.
        var adminRoleId = await db.Roles.Where(r => r.Name == SystemRoles.Administrator).Select(r => r.Id).FirstAsync();
        var willBeAdmin = dto.IsActive && dto.RoleIds.Contains(adminRoleId);
        if (!willBeAdmin && dto.Id != null)
        {
            var otherAdmins = await db.UserRoles.CountAsync(ur => ur.RoleId == adminRoleId && ur.User.IsActive && ur.UserId != dto.Id);
            if (otherAdmins == 0) throw new BusinessRuleException("At least one active administrator must remain.");
        }

        user.Username = uname;
        user.FullName = dto.FullName.Trim();
        user.Designation = dto.Designation;
        user.SignatureText = dto.SignatureText;
        user.IsActive = dto.IsActive;

        var existing = user.UserRoles.ToList();
        foreach (var ur in existing.Where(x => !dto.RoleIds.Contains(x.RoleId))) user.UserRoles.Remove(ur);
        foreach (var rid in dto.RoleIds.Where(r => existing.All(x => x.RoleId != r)))
            user.UserRoles.Add(new UserRole { RoleId = rid });

        await db.SaveChangesAsync();
    }

    public async Task<List<(Permission Permission, bool Granted)>> GetRolePermissionsAsync(int roleId)
    {
        _user.Require(Permissions.UsersManage);
        await using var db = _factory.Create();
        var granted = (await db.RolePermissions.Where(rp => rp.RoleId == roleId).Select(rp => rp.PermissionId).ToListAsync()).ToHashSet();
        var all = await db.Permissions.AsNoTracking().OrderBy(p => p.Group).ThenBy(p => p.Code).ToListAsync();
        return all.Select(p => (p, granted.Contains(p.Id))).ToList();
    }

    public async Task SaveRolePermissionsAsync(int roleId, IEnumerable<int> permissionIds)
    {
        _user.Require(Permissions.UsersManage);
        await using var db = _factory.Create();
        var role = await db.Roles.Include(r => r.RolePermissions).FirstAsync(r => r.Id == roleId);
        var wanted = permissionIds.ToHashSet();
        if (role.Name == SystemRoles.Administrator)
        {
            // The administrator role must always be able to manage users and settings.
            var must = await db.Permissions.Where(p => p.Code == Permissions.UsersManage || p.Code == Permissions.SettingsManage)
                .Select(p => p.Id).ToListAsync();
            foreach (var m in must) wanted.Add(m);
        }
        foreach (var rp in role.RolePermissions.Where(x => !wanted.Contains(x.PermissionId)).ToList()) role.RolePermissions.Remove(rp);
        foreach (var pid in wanted.Where(p => role.RolePermissions.All(x => x.PermissionId != p)))
            role.RolePermissions.Add(new RolePermission { PermissionId = pid });
        await db.SaveChangesAsync();
    }
}
