using Microsoft.AspNetCore.Mvc;
using RPMP.Models;
using System.IO;

namespace RPMP.Controllers
{
    public class AdminController : Controller
    {
        private const string SystemEmail = "arxiv@system.local";

        private readonly PaperRepository _paperRepository;
        private readonly UserRepository _userRepository;
        private readonly AdminRepository _adminRepository;
        private readonly EngagementRepository _engagementRepository;
        private readonly IWebHostEnvironment _environment;

        public AdminController(
            PaperRepository paperRepository,
            UserRepository userRepository,
            AdminRepository adminRepository,
            EngagementRepository engagementRepository,
            IWebHostEnvironment environment)
        {
            _paperRepository = paperRepository;
            _userRepository = userRepository;
            _adminRepository = adminRepository;
            _engagementRepository = engagementRepository;
            _environment = environment;
        }

        private bool IsAdmin()
        {
            return HttpContext.Session.GetString("UserRole") == "Admin";
        }

        public IActionResult Dashboard()
        {
            if (!IsAdmin())
            {
                return RedirectToAction("Login", "Account");
            }

            var model = new DashboardViewModel
            {
                Stats = _paperRepository.GetStats(),
                Categories = _adminRepository.GetPapersByCategory(),
                Months = _adminRepository.GetMonthlyPapers(6),
                Roles = GetRoleCounts(),
                TopViewed = _engagementRepository.GetMostViewed(5)
                    .Select(p => new ChartPoint { Label = Shorten(p.Title, 45), Value = p.ViewCount })
                    .ToList()
            };

            return View(model);
        }

        public IActionResult Categories()
        {
            if (!IsAdmin())
            {
                return RedirectToAction("Login", "Account");
            }

            var categories = _paperRepository.GetAllCategories();
            return View(categories);
        }

        [HttpPost]
        public IActionResult AddCategory(string categoryName)
        {
            if (!IsAdmin())
            {
                return RedirectToAction("Login", "Account");
            }

            if (!string.IsNullOrWhiteSpace(categoryName))
            {
                try
                {
                    _paperRepository.AddCategory(categoryName.Trim());
                    TempData["Message"] = "Category added.";
                    TempData["MessageType"] = "success";
                }
                catch (Exception)
                {
                    TempData["Message"] = "Could not add the category. It may already exist.";
                    TempData["MessageType"] = "warning";
                }
            }

            return RedirectToAction("Categories");
        }

        [HttpPost]
        public IActionResult DeleteCategory(int categoryId)
        {
            if (!IsAdmin())
            {
                return RedirectToAction("Login", "Account");
            }

            if (_adminRepository.IsCategoryInUse(categoryId))
            {
                TempData["Message"] = "This category still has papers in it, so it cannot be deleted.";
                TempData["MessageType"] = "warning";
                return RedirectToAction("Categories");
            }

            _paperRepository.DeleteCategory(categoryId);
            TempData["Message"] = "Category deleted.";
            TempData["MessageType"] = "success";
            return RedirectToAction("Categories");
        }

        public IActionResult Users()
        {
            if (!IsAdmin())
            {
                return RedirectToAction("Login", "Account");
            }

            var users = _userRepository.GetAllUsers();
            return View(users);
        }

        public IActionResult Papers()
        {
            if (!IsAdmin())
            {
                return RedirectToAction("Login", "Account");
            }

            var papers = _adminRepository.GetAllPapers();
            return View(papers);
        }

        [HttpPost]
        public IActionResult DeletePaper(int paperId)
        {
            if (!IsAdmin())
            {
                return RedirectToAction("Login", "Account");
            }

            string filePath;
            bool deleted = _adminRepository.DeletePaper(paperId, out filePath);

            if (deleted)
            {
                // Remove the uploaded PDF from disk. arXiv links are never touched.
                if (!string.IsNullOrEmpty(filePath) && filePath.StartsWith("/uploads/"))
                {
                    string fullPath = Path.Combine(_environment.WebRootPath, "uploads", Path.GetFileName(filePath));
                    if (System.IO.File.Exists(fullPath))
                    {
                        try
                        {
                            System.IO.File.Delete(fullPath);
                        }
                        catch (IOException)
                        {
                        }
                    }
                }

                TempData["Message"] = "Paper and its comments were deleted.";
                TempData["MessageType"] = "success";
            }
            else
            {
                TempData["Message"] = "Paper not found.";
                TempData["MessageType"] = "warning";
            }

            return RedirectToAction("Papers");
        }

        [HttpPost]
        public IActionResult DeleteComment(int commentId, int paperId)
        {
            if (!IsAdmin())
            {
                return RedirectToAction("Login", "Account");
            }

            _adminRepository.DeleteComment(commentId);
            return RedirectToAction("Details", "Paper", new { id = paperId });
        }

        // ---------- helpers for the charts ----------

        // Counts real users by role. The arXiv system account is left out.
        private List<ChartPoint> GetRoleCounts()
        {
            var users = _userRepository.GetAllUsers()
                .Where(u => u.Email != SystemEmail)
                .ToList();

            return new List<ChartPoint>
            {
                new ChartPoint { Label = "Students", Value = users.Count(u => u.Role == "Student") },
                new ChartPoint { Label = "Faculty", Value = users.Count(u => u.Role == "Faculty") },
                new ChartPoint { Label = "Admins", Value = users.Count(u => u.Role == "Admin") }
            };
        }

        private static string Shorten(string text, int maxLength)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= maxLength)
            {
                return text;
            }

            return text.Substring(0, maxLength - 3) + "...";
        }
    }
}