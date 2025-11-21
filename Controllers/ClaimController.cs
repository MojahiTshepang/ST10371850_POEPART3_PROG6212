using Microsoft.AspNetCore.Mvc;
using CMCS.Models;
using CMCS.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using CMCS.Services;

namespace CMCS.Controllers
{
    public class ClaimController : BaseController
    {
        private readonly ApplicationDbContext _context;
        private readonly IWebHostEnvironment _environment;
        private readonly ILogger<ClaimController> _logger;
        private readonly IClaimService _claimService;

        public ClaimController(ApplicationDbContext context, IWebHostEnvironment environment,
                             ILogger<ClaimController> logger, IClaimService claimService)
        {
            _context = context;
            _environment = environment;
            _logger = logger;
            _claimService = claimService;
        }

        // GET: Claim
        public async Task<IActionResult> Index()
        {
            var authCheck = RedirectToLoginIfNotAuthenticated();
            if (authCheck != null) return authCheck;

            var claims = await _context.Claims
                .Include(c => c.Lecturer)
                .Include(c => c.Documents)
                .OrderByDescending(c => c.DateSubmitted)
                .ToListAsync();

            return View(claims);
        }

        // GET: Claim/MyClaims
        public async Task<IActionResult> MyClaims()
        {
            var authCheck = RedirectToLoginIfNotAuthenticated();
            if (authCheck != null) return authCheck;

            var userId = GetCurrentUserId();
            if (userId == 0)
            {
                TempData["ErrorMessage"] = "Unable to identify current user.";
                return RedirectToAction("Login", "Account");
            }

            var lecturer = await _context.Lecturers.Include(l => l.User).FirstOrDefaultAsync(l => l.User != null && l.User.UserID == userId);
            if (lecturer == null)
            {
                TempData["ErrorMessage"] = "Lecturer profile not found. Please contact support.";
                return RedirectToAction("Login", "Account");
            }

            var claims = await _context.Claims
                .Include(c => c.Lecturer)
                .Include(c => c.Documents)
                .Where(c => c.LecturerID == lecturer.LecturerID)
                .OrderByDescending(c => c.DateSubmitted)
                .ToListAsync();

            return View(claims);
        }

        // GET: Claim/Submit
        public IActionResult Submit()
        {
            var authCheck = RedirectToLoginIfNotAuthenticated();
            if (authCheck != null) return authCheck;

            return View(new Claim());
        }

        // POST: Claim/Submit
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Submit(Claim claim, IFormFileCollection files)
        {
            var authCheck = RedirectToLoginIfNotAuthenticated();
            if (authCheck != null) return authCheck;

            var userId = GetCurrentUserId();
            if (userId == 0)
            {
                TempData["ErrorMessage"] = "Unable to identify current user.";
                return RedirectToAction("Login", "Account");
            }

            var lecturer = await _context.Lecturers.Include(l => l.User).FirstOrDefaultAsync(l => l.User != null && l.User.UserID == userId);
            if (lecturer == null)
            {
                TempData["ErrorMessage"] = "Lecturer profile not found. Please contact support.";
                return RedirectToAction("Login", "Account");
            }

            if (ModelState.IsValid)
            {
                try
                {
                    // Set lecturer ID
                    claim.LecturerID = lecturer.LecturerID;

                    // Use ClaimService for creation
                    IFormFile file = files?.FirstOrDefault();
                    var result = await _claimService.CreateAsync(claim, file);

                    TempData["SuccessMessage"] = "Claim submitted successfully!";
                    return RedirectToAction("MyClaims", "Claim");
                }
                catch (ArgumentException ex)
                {
                    _logger.LogError(ex, "Validation error in claim submission");
                    ModelState.AddModelError("", ex.Message);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error submitting claim");
                    ModelState.AddModelError("", $"An error occurred while submitting the claim: {ex.Message}");
                }
            }
            else
            {
                _logger.LogWarning("ModelState invalid in claim submission");
                foreach (var error in ModelState.Values.SelectMany(v => v.Errors))
                {
                    _logger.LogWarning($"Model error: {error.ErrorMessage}");
                }
            }

            return View(claim);
        }

        // GET: Claim/Details/5
        public async Task<IActionResult> Details(int? id)
        {
            var authCheck = RedirectToLoginIfNotAuthenticated();
            if (authCheck != null) return authCheck;

            if (id == null) return NotFound();

            var claim = await _context.Claims
                .Include(c => c.Lecturer)
                .Include(c => c.Documents)
                .FirstOrDefaultAsync(m => m.ClaimID == id);

            if (claim == null) return NotFound();

            // Check permissions
            var currentUserId = GetCurrentUserId();
            var userRole = GetCurrentUserRole();

            if (claim.LecturerID != currentUserId && userRole != "AcademicManager" && userRole != "ProgrammeCoordinator")
            {
                TempData["ErrorMessage"] = "You do not have permission to view this claim.";
                return RedirectToAction("MyClaims");
            }

            return View(claim);
        }

        // GET: Claim/Edit/5 - EDIT FUNCTIONALITY ADDED
        public async Task<IActionResult> Edit(int? id)
        {
            var authCheck = RedirectToLoginIfNotAuthenticated();
            if (authCheck != null) return authCheck;

            if (id == null)
            {
                return NotFound();
            }

            var claim = await _context.Claims
                .Include(c => c.Lecturer)
                .Include(c => c.Documents)
                .FirstOrDefaultAsync(c => c.ClaimID == id);

            if (claim == null)
            {
                return NotFound();
            }

            // Check if user can edit this claim
            var currentUserId = GetCurrentUserId();
            var userRole = GetCurrentUserRole();

            if (!CanUserEditClaim(claim, currentUserId, userRole))
            {
                TempData["ErrorMessage"] = "You do not have permission to edit this claim.";
                return RedirectToAction("Details", new { id = id });
            }

            return View(claim);
        }

        // POST: Claim/Edit/5 - EDIT FUNCTIONALITY ADDED
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Claim claim, IFormFileCollection files)
        {
            var authCheck = RedirectToLoginIfNotAuthenticated();
            if (authCheck != null) return authCheck;

            if (id != claim.ClaimID)
            {
                return NotFound();
            }

            // Check if user can edit this claim
            var currentUserId = GetCurrentUserId();
            var userRole = GetCurrentUserRole();
            var existingClaim = await _context.Claims.FindAsync(id);

            if (existingClaim == null || !CanUserEditClaim(existingClaim, currentUserId, userRole))
            {
                TempData["ErrorMessage"] = "You do not have permission to edit this claim.";
                return RedirectToAction("Details", new { id = id });
            }

            if (ModelState.IsValid)
            {
                try
                {
                    // Update only editable fields
                    existingClaim.TotalHours = claim.TotalHours;
                    existingClaim.HourlyRate = claim.HourlyRate;
                    existingClaim.Notes = claim.Notes;

                    // If edited by coordinator/manager, add a note
                    if (userRole != "Lecturer")
                    {
                        existingClaim.Notes += $"\n\n[Edited by {userRole} on {DateTime.Now:dd MMM yyyy}]";
                    }

                    _context.Update(existingClaim);
                    await _context.SaveChangesAsync();

                    // Handle new file uploads
                    if (files != null && files.Count > 0)
                    {
                        await HandleFileUploads(existingClaim.ClaimID, files);
                    }

                    TempData["SuccessMessage"] = "Claim updated successfully!";
                    return RedirectToAction("Details", new { id = existingClaim.ClaimID });
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!ClaimExists(claim.ClaimID))
                    {
                        return NotFound();
                    }
                    else
                    {
                        throw;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error updating claim");
                    ModelState.AddModelError("", "An error occurred while updating the claim.");
                }
            }

            return View(claim);
        }

        // Helper method to check edit permissions - ADDED
        private bool CanUserEditClaim(Claim claim, int currentUserId, string userRole)
        {
            // Lecturers can edit their own claims only if status is Submitted/Pending
            if (userRole == "Lecturer" && claim.LecturerID == currentUserId &&
                (claim.Status == "Submitted" || claim.Status == "Pending"))
            {
                return true;
            }

            // Coordinators can edit claims that are Submitted or Pending
            if (userRole == "ProgrammeCoordinator" &&
                (claim.Status == "Submitted" || claim.Status == "Pending"))
            {
                return true;
            }

            // Academic Managers can edit claims that are Submitted, Pending, or ApprovedByProgrammeCoordinator
            if (userRole == "AcademicManager" &&
                (claim.Status == "Submitted" || claim.Status == "Pending" || claim.Status == "ApprovedByProgrammeCoordinator"))
            {
                return true;
            }

            return false;
        }

        // File upload helper method - ADDED
        private async Task HandleFileUploads(int claimId, IFormFileCollection files)
        {
            var safeClaimId = claimId.ToString().Replace("..", "").Replace("/", "").Replace("\\", "");
            var uploadsFolder = Path.Combine(_environment.WebRootPath, "uploads", "claims", safeClaimId);

            var uploadsBasePath = Path.Combine(_environment.WebRootPath, "uploads");
            if (!Directory.Exists(uploadsBasePath))
            {
                Directory.CreateDirectory(uploadsBasePath);
            }

            if (!Directory.Exists(uploadsFolder))
            {
                Directory.CreateDirectory(uploadsFolder);
            }

            foreach (var file in files)
            {
                if (file.Length > 0)
                {
                    try
                    {
                        // Validate file type
                        var allowedExtensions = new[] { ".pdf", ".docx", ".xlsx", ".doc", ".xls" };
                        var fileExtension = Path.GetExtension(file.FileName).ToLowerInvariant();

                        if (!allowedExtensions.Contains(fileExtension))
                        {
                            throw new InvalidOperationException($"File type {fileExtension} is not allowed. Only PDF, DOCX, and XLSX files are permitted.");
                        }

                        // Validate file size (10MB limit)
                        if (file.Length > 10 * 1024 * 1024)
                        {
                            throw new InvalidOperationException("File size cannot exceed 10MB.");
                        }

                        var fileName = $"{Guid.NewGuid()}{fileExtension}";
                        var filePath = Path.Combine(uploadsFolder, fileName);

                        using (var stream = new FileStream(filePath, FileMode.Create))
                        {
                            await file.CopyToAsync(stream);
                        }

                        var document = new Document
                        {
                            ClaimID = claimId,
                            FileName = file.FileName,
                            FilePath = filePath,
                            FileSize = file.Length,
                            FileType = fileExtension,
                            UploadDate = DateTime.Now
                        };

                        _context.Documents.Add(document);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "An error occurred while uploading a file.");
                    }
                }
            }

            await _context.SaveChangesAsync();
        }

        // Approve Claim action for Coordinators and Managers - ADDED
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveClaim(int id)
        {
            var authCheck = RedirectToLoginIfNotAuthenticated();
            if (authCheck != null) return authCheck;

            var userRole = GetCurrentUserRole();
            var claim = await _context.Claims.FindAsync(id);

            if (claim == null)
            {
                return NotFound();
            }

            if (userRole == "ProgrammeCoordinator" && claim.Status == "Submitted")
            {
                claim.Status = ClaimStatus.ApprovedByProgrammeCoordinator;
            }
            else if (userRole == "AcademicManager" && claim.Status == "ApprovedByProgrammeCoordinator")
            {
                claim.Status = ClaimStatus.ApprovedByAcademicManager;
            }
            else
            {
                TempData["ErrorMessage"] = "You cannot approve this claim in its current status.";
                return RedirectToAction("Details", new { id = id });
            }

            _context.Update(claim);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = "Claim approved successfully!";
            return RedirectToAction("Details", new { id = id });
        }

        // Reject Claim with reason - ADDED
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectClaimWithReason(int id, string rejectionReason)
        {
            var authCheck = RedirectToLoginIfNotAuthenticated();
            if (authCheck != null) return authCheck;

            var userRole = GetCurrentUserRole();
            var claim = await _context.Claims.FindAsync(id);

            if (claim == null)
            {
                return NotFound();
            }

            // Both coordinators and managers can reject claims
            if (userRole == "ProgrammeCoordinator" || userRole == "AcademicManager")
            {
                claim.Status = ClaimStatus.Rejected;
                claim.RejectionReason = rejectionReason;

                _context.Update(claim);
                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = "Claim rejected successfully!";
            }
            else
            {
                TempData["ErrorMessage"] = "You do not have permission to reject claims.";
            }

            return RedirectToAction("Details", new { id = id });
        }

        private bool ClaimExists(int id)
        {
            return _context.Claims.Any(e => e.ClaimID == id);
        }
    }
}