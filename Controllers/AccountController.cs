using Microsoft.AspNetCore.Mvc;
using CMCS.Models;
using CMCS.Data;
using Microsoft.EntityFrameworkCore;

namespace CMCS.Controllers
{
    public class AccountController : Controller
    {
        private readonly ApplicationDbContext _context;

        public AccountController(ApplicationDbContext context)
        {
            _context = context;
        }

        public IActionResult Login()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(User user)
        {
            // Check for hardcoded admin credentials from environment variables
            var adminUsername = Environment.GetEnvironmentVariable("ADMIN_USERNAME");
            var adminPassword = Environment.GetEnvironmentVariable("ADMIN_PASSWORD");

            if (!string.IsNullOrEmpty(adminUsername) && !string.IsNullOrEmpty(adminPassword) &&
                user.Username == adminUsername && user.Password == adminPassword)
            {
                HttpContext.Session.SetString("UserId", "-1");
                HttpContext.Session.SetString("UserRole", "AcademicManager");
                HttpContext.Session.SetString("Username", adminUsername);
                TempData["SuccessMessage"] = $"Welcome back, {adminUsername} (Admin)!";
                return RedirectToAction("Dashboard", "AcademicManager");
            }

            if (ModelState.IsValid)
            {
                Console.WriteLine($"🔐 LOGIN ATTEMPT: Username={user.Username}");

                var foundUser = await _context.Users
                    .FirstOrDefaultAsync(u => u.Username == user.Username && u.Password == user.Password);

                if (foundUser != null)
                {
                    Console.WriteLine($"✅ LOGIN SUCCESS: User={foundUser.Username}, Role={foundUser.Role}, Approved={foundUser.IsApproved}");

                    // Check if user needs approval (only for ProgrammeCoordinator and AcademicManager)
                    if ((foundUser.Role == "ProgrammeCoordinator" || foundUser.Role == "AcademicManager") && !foundUser.IsApproved)
                    {
                        Console.WriteLine($"❌ LOGIN REJECTED: User needs approval");
                        ModelState.AddModelError("", "Your account is awaiting approval from an Academic Manager.");

                        // Show helpful message about who to contact
                        var approvers = await _context.Users
                            .Where(u => u.IsApproved && u.Role == "AcademicManager")
                            .Select(u => u.Username)
                            .ToListAsync();

                        if (approvers.Any())
                        {
                            ModelState.AddModelError("", $"Please contact: {string.Join(", ", approvers)} for approval.");
                        }
                        else
                        {
                            ModelState.AddModelError("", "No Academic Managers are available to approve your account. Please contact system administrator.");
                        }

                        return View(user);
                    }

                    // Set session
                    HttpContext.Session.SetString("UserId", foundUser.UserID.ToString());
                    HttpContext.Session.SetString("UserRole", foundUser.Role ?? "");
                    HttpContext.Session.SetString("Username", foundUser.Username ?? "");

                    Console.WriteLine($"🎯 SESSION SET: UserId={HttpContext.Session.GetString("UserId")}, Role={HttpContext.Session.GetString("UserRole")}");

                    TempData["SuccessMessage"] = $"Welcome back, {foundUser.Username}!";

                    // Redirect based on role
                    var userRole = foundUser.Role?.ToLower() ?? "";
                    Console.WriteLine($"🔄 REDIRECTING: To {userRole} dashboard");

                    return userRole switch
                    {
                        "academicmanager" => RedirectToAction("Dashboard", "AcademicManager"),
                        "programmecoordinator" => RedirectToAction("Dashboard", "ProgrammeCoordinator"),
                        "lecturer" => RedirectToAction("Dashboard", "Lecturer"),
                        _ => RedirectToAction("Index", "Home")
                    };
                }
                else
                {
                    Console.WriteLine($"❌ LOGIN FAILED: Invalid credentials");
                    ModelState.AddModelError("", "Invalid username or password.");
                }
            }
            return View(user);
        }

        public IActionResult Register()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(User user, string ConfirmPassword)
        {
            if (ModelState.IsValid)
            {
                // Check if passwords match
                if (user.Password != ConfirmPassword)
                {
                    ModelState.AddModelError("", "Passwords do not match.");
                    return View(user);
                }

                // Check if username already exists
                var existingUser = await _context.Users
                    .FirstOrDefaultAsync(u => u.Username == user.Username);

                if (existingUser != null)
                {
                    ModelState.AddModelError("Username", "Username already exists.");
                    return View(user);
                }

                // Validate role
                var allowedRoles = new[] { "Lecturer", "ProgrammeCoordinator", "AcademicManager" };
                if (string.IsNullOrEmpty(user.Role) || !allowedRoles.Contains(user.Role))
                {
                    ModelState.AddModelError("Role", "Please select a valid role.");
                    return View(user);
                }

                Console.WriteLine($"📝 REGISTERING: Username={user.Username}, Role={user.Role}");

                // IMPROVED AUTO-APPROVE LOGIC
                var isApproved = user.Role == "Lecturer"; // Auto-approve lecturers

                // For Programme Coordinators and Academic Managers
                if (user.Role == "AcademicManager" || user.Role == "ProgrammeCoordinator")
                {
                    // Check if any approved Academic Manager exists
                    var hasApprovedAcademicManager = await _context.Users
                        .AnyAsync(u => u.Role == "AcademicManager" && u.IsApproved);

                    // Check if any approved Programme Coordinator exists  
                    var hasApprovedProgrammeCoordinator = await _context.Users
                        .AnyAsync(u => u.Role == "ProgrammeCoordinator" && u.IsApproved);

                    // Auto-approve if no approved managers/coordinators exist
                    if (!hasApprovedAcademicManager && !hasApprovedProgrammeCoordinator)
                    {
                        isApproved = true;
                        Console.WriteLine($"🎉 AUTO-APPROVING: First {user.Role} in system - {user.Username}");
                    }
                    // Auto-approve Academic Managers if no managers exist but coordinators do
                    else if (user.Role == "AcademicManager" && !hasApprovedAcademicManager)
                    {
                        isApproved = true;
                        Console.WriteLine($"🎉 AUTO-APPROVING: First Academic Manager - {user.Username}");
                    }
                    // Auto-approve Programme Coordinators if no coordinators exist but managers do
                    else if (user.Role == "ProgrammeCoordinator" && !hasApprovedProgrammeCoordinator && hasApprovedAcademicManager)
                    {
                        isApproved = true;
                        Console.WriteLine($"🎉 AUTO-APPROVING: First Programme Coordinator - {user.Username}");
                    }
                    else
                    {
                        Console.WriteLine($"⏳ USER NEEDS APPROVAL: {user.Username} ({user.Role})");
                    }
                }

                var userToSave = new User
                {
                    Username = user.Username,
                    Password = user.Password,
                    Role = user.Role,
                    IsApproved = isApproved,
                    Email = user.Email
                };

                _context.Users.Add(userToSave);
                await _context.SaveChangesAsync();

                Console.WriteLine($"✅ USER CREATED: ID={userToSave.UserID}, Role={userToSave.Role}, Approved={userToSave.IsApproved}");

                // Create Lecturer profile if needed
                if (userToSave.Role == "Lecturer")
                {
                    var lecturerToSave = new Lecturer
                    {
                        UserID = userToSave.UserID,
                        Name = userToSave.Username,
                        Email = userToSave.Email
                    };
                    _context.Lecturers.Add(lecturerToSave);
                    await _context.SaveChangesAsync();
                    Console.WriteLine($"👨‍🏫 LECTURER PROFILE: Created for UserID={userToSave.UserID}");
                }

                if (isApproved)
                {
                    TempData["SuccessMessage"] = "Registration successful! You can now login.";
                }
                else
                {
                    TempData["SuccessMessage"] = $"Registration successful! Your account is pending approval from an Academic Manager. Please contact an existing Academic Manager for approval.";
                }

                return RedirectToAction("Login");
            }
            return View(user);
        }

        public IActionResult Logout()
        {
            var username = HttpContext.Session.GetString("Username");
            Console.WriteLine($"🚪 LOGOUT: User={username}");

            HttpContext.Session.Clear();
            TempData["SuccessMessage"] = "You have been logged out successfully.";
            return RedirectToAction("Index", "Home");
        }

        // Debug action to check users in database
        public async Task<IActionResult> DebugUsers()
        {
            var users = await _context.Users.ToListAsync();
            var userInfo = users.Select(u => new {
                u.UserID,
                u.Username,
                u.Role,
                u.IsApproved,
                u.Email
            }).ToList();

            Console.WriteLine("📊 DEBUG USERS:");
            foreach (var user in userInfo)
            {
                Console.WriteLine($"   👤 {user.Username} ({user.Role}) - Approved: {user.IsApproved}");
            }

            return Json(userInfo);
        }

        // NEW: Check pending users
        public async Task<IActionResult> PendingUsers()
        {
            var pendingUsers = await _context.Users
                .Where(u => !u.IsApproved && (u.Role == "ProgrammeCoordinator" || u.Role == "AcademicManager"))
                .ToListAsync();

            Console.WriteLine("=== PENDING USERS NEEDING APPROVAL ===");
            foreach (var user in pendingUsers)
            {
                Console.WriteLine($"❌ PENDING: {user.Username} ({user.Role})");
            }

            return Json(pendingUsers.Select(u => new { u.Username, u.Role, u.IsApproved }));
        }

        // NEW: Quick approve all users (for testing)
        public async Task<IActionResult> ApproveAllUsers()
        {
            var pendingUsers = await _context.Users
                .Where(u => !u.IsApproved && (u.Role == "ProgrammeCoordinator" || u.Role == "AcademicManager"))
                .ToListAsync();

            foreach (var user in pendingUsers)
            {
                user.IsApproved = true;
                _context.Update(user);
                Console.WriteLine($"✅ MANUALLY APPROVED: {user.Username}");
            }

            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Approved {pendingUsers.Count} pending users! They can now login.";
            return RedirectToAction("Login");
        }
    }
}