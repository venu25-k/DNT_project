using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using RPMP.Models;
using System.IO;

namespace RPMP.Controllers
{
    public class PaperController : Controller
    {
        private const long MaxFileSizeBytes = 10 * 1024 * 1024; // 10 MB

        private readonly PaperRepository _paperRepository;
        private readonly CommentRepository _commentRepository;
        private readonly NotificationRepository _notificationRepository;
        private readonly EngagementRepository _engagementRepository;
        private readonly IWebHostEnvironment _environment;

        public PaperController(
            PaperRepository paperRepository,
            CommentRepository commentRepository,
            NotificationRepository notificationRepository,
            EngagementRepository engagementRepository,
            IWebHostEnvironment environment)
        {
            _paperRepository = paperRepository;
            _commentRepository = commentRepository;
            _notificationRepository = notificationRepository;
            _engagementRepository = engagementRepository;
            _environment = environment;
        }

        // ---------- upload ----------

        [HttpGet]
        public IActionResult Upload()
        {
            if (HttpContext.Session.GetString("UserId") == null)
            {
                return RedirectToAction("Login", "Account");
            }

            ViewBag.Categories = _paperRepository.GetAllCategories();
            return View();
        }

        [HttpPost]
        public IActionResult Upload(ResearchPaper paper, IFormFile file)
        {
            string userId = HttpContext.Session.GetString("UserId");
            if (userId == null)
            {
                return RedirectToAction("Login", "Account");
            }

            string error = ValidateUpload(paper, file);
            if (error != null)
            {
                ViewBag.Error = error;
                ViewBag.Categories = _paperRepository.GetAllCategories();
                return View();
            }

            paper.AuthorId = int.Parse(userId);
            paper.FilePath = SaveUploadedFile(file);

            bool success = _paperRepository.UploadPaper(paper);
            if (success)
            {
                return RedirectToAction("MyPapers");
            }

            ViewBag.Error = "Upload failed. Please try again.";
            ViewBag.Categories = _paperRepository.GetAllCategories();
            return View();
        }

        // ---------- my papers ----------

        public IActionResult MyPapers()
        {
            string userId = HttpContext.Session.GetString("UserId");
            if (userId == null)
            {
                return RedirectToAction("Login", "Account");
            }

            int authorId = int.Parse(userId);
            var papers = _paperRepository.GetPapersByAuthor(authorId);
            _engagementRepository.FillStats(papers);

            // The student has now seen their review results, so clear the notification badge.
            _notificationRepository.MarkAllSeen(authorId);

            return View(papers);
        }

        // ---------- revise and resubmit ----------

        [HttpGet]
        public IActionResult Revise(int id)
        {
            string userId = HttpContext.Session.GetString("UserId");
            if (userId == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var paper = _paperRepository.GetPaperById(id);
            if (paper == null || paper.AuthorId != int.Parse(userId) || paper.Status != "Rejected" || paper.IsExternal)
            {
                return RedirectToAction("MyPapers");
            }

            ViewBag.Categories = _paperRepository.GetAllCategories();
            return View(paper);
        }

        [HttpPost]
        public IActionResult Revise(ResearchPaper paper, IFormFile file)
        {
            string userId = HttpContext.Session.GetString("UserId");
            if (userId == null)
            {
                return RedirectToAction("Login", "Account");
            }

            // Always check against the saved paper, never trust the posted form fields.
            var existing = _paperRepository.GetPaperById(paper.PaperId);
            if (existing == null || existing.AuthorId != int.Parse(userId) || existing.Status != "Rejected" || existing.IsExternal)
            {
                return RedirectToAction("MyPapers");
            }

            string error = ValidateUpload(paper, file);
            if (error != null)
            {
                paper.Remarks = existing.Remarks;
                ViewBag.Error = error;
                ViewBag.Categories = _paperRepository.GetAllCategories();
                return View(paper);
            }

            string oldFilePath = existing.FilePath;

            paper.AuthorId = existing.AuthorId;
            paper.FilePath = SaveUploadedFile(file);

            bool success = _engagementRepository.ResubmitPaper(paper);
            if (success)
            {
                DeleteLocalFile(oldFilePath);
                TempData["Message"] = "Your revised paper was resubmitted and is waiting for review.";
                TempData["MessageType"] = "success";
                return RedirectToAction("MyPapers");
            }

            DeleteLocalFile(paper.FilePath);
            paper.Remarks = existing.Remarks;
            ViewBag.Error = "Resubmission failed. Please try again.";
            ViewBag.Categories = _paperRepository.GetAllCategories();
            return View(paper);
        }

        // ---------- details, comments, ratings ----------

        public IActionResult Details(int id)
        {
            string userIdText = HttpContext.Session.GetString("UserId");
            if (userIdText == null)
            {
                return RedirectToAction("Login", "Account");
            }

            int userId = int.Parse(userIdText);
            string role = HttpContext.Session.GetString("UserRole");

            var paper = _paperRepository.GetPaperById(id);
            if (paper == null)
            {
                return NotFound();
            }

            // Papers that are not approved can only be seen by their author, Faculty and Admin.
            bool isOwner = paper.AuthorId == userId;
            if (paper.Status != "Approved" && !isOwner && role != "Faculty" && role != "Admin")
            {
                return NotFound();
            }

            // Count a view when someone other than the author opens an approved paper.
            if (paper.Status == "Approved" && !isOwner)
            {
                _engagementRepository.IncrementViews(id);
            }

            _engagementRepository.FillStats(new List<ResearchPaper> { paper });

            ViewBag.Comments = _commentRepository.GetCommentsByPaper(id);
            ViewBag.Similar = paper.Status == "Approved"
                ? _engagementRepository.GetSimilar(paper.CategoryId, paper.PaperId, 3)
                : new List<ResearchPaper>();
            ViewBag.MyRating = _engagementRepository.GetUserRating(id, userId);
            ViewBag.IsSaved = _engagementRepository.IsBookmarked(userId, id);
            ViewBag.CanRate = paper.Status == "Approved" && !isOwner;

            return View(paper);
        }

        [HttpPost]
        public IActionResult AddComment(int paperId, string commentText)
        {
            string userName = HttpContext.Session.GetString("UserName");
            if (userName == null)
            {
                return RedirectToAction("Login", "Account");
            }

            if (!string.IsNullOrWhiteSpace(commentText))
            {
                if (commentText.Length > 1000)
                {
                    commentText = commentText.Substring(0, 1000);
                }

                Comment comment = new Comment
                {
                    PaperId = paperId,
                    CommenterName = userName,
                    CommentText = commentText
                };
                _commentRepository.AddComment(comment);
            }

            return RedirectToAction("Details", new { id = paperId });
        }

        [HttpPost]
        public IActionResult Rate(int paperId, int stars)
        {
            string userIdText = HttpContext.Session.GetString("UserId");
            if (userIdText == null)
            {
                return RedirectToAction("Login", "Account");
            }

            int userId = int.Parse(userIdText);

            if (stars >= 1 && stars <= 5)
            {
                var paper = _paperRepository.GetPaperById(paperId);

                // Only approved papers can be rated, and nobody can rate their own paper.
                if (paper != null && paper.Status == "Approved" && paper.AuthorId != userId)
                {
                    _engagementRepository.SaveRating(paperId, userId, stars);
                }
            }

            return RedirectToAction("Details", new { id = paperId });
        }

        // ---------- helpers ----------

        private string SaveUploadedFile(IFormFile file)
        {
            string uploadsFolder = Path.Combine(_environment.WebRootPath, "uploads");
            if (!Directory.Exists(uploadsFolder))
            {
                Directory.CreateDirectory(uploadsFolder);
            }

            string safeName = Path.GetFileName(file.FileName).Replace(" ", "_");
            if (safeName.Length > 100)
            {
                safeName = safeName.Substring(safeName.Length - 100);
            }

            string uniqueFileName = System.Guid.NewGuid().ToString() + "_" + safeName;
            string fullPath = Path.Combine(uploadsFolder, uniqueFileName);

            using (FileStream stream = new FileStream(fullPath, FileMode.Create))
            {
                file.CopyTo(stream);
            }

            return "/uploads/" + uniqueFileName;
        }

        // Only deletes our own uploads, never arXiv links.
        private void DeleteLocalFile(string webPath)
        {
            if (string.IsNullOrEmpty(webPath) || !webPath.StartsWith("/uploads/"))
            {
                return;
            }

            string fullPath = Path.Combine(_environment.WebRootPath, "uploads", Path.GetFileName(webPath));

            try
            {
                if (System.IO.File.Exists(fullPath))
                {
                    System.IO.File.Delete(fullPath);
                }
            }
            catch (IOException)
            {
            }
        }

        // Returns an error message, or null when everything is valid.
        private string ValidateUpload(ResearchPaper paper, IFormFile file)
        {
            if (string.IsNullOrWhiteSpace(paper.Title) || string.IsNullOrWhiteSpace(paper.Abstract))
            {
                return "Title and abstract are required.";
            }

            if (paper.Title.Length > 250)
            {
                return "Title is too long. Please keep it under 250 characters.";
            }

            if (!string.IsNullOrWhiteSpace(paper.CoAuthors) && paper.CoAuthors.Length > 300)
            {
                return "Co-authors list is too long. Please keep it under 300 characters.";
            }

            if (file == null || file.Length == 0)
            {
                return "Please choose a PDF file to upload.";
            }

            if (file.Length > MaxFileSizeBytes)
            {
                return "File is too large. The maximum allowed size is 10 MB.";
            }

            string extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (extension != ".pdf")
            {
                return "Only PDF files are allowed.";
            }

            // A real PDF always starts with the characters "%PDF".
            byte[] header = new byte[4];
            using (Stream stream = file.OpenReadStream())
            {
                int bytesRead = stream.Read(header, 0, 4);
                bool looksLikePdf = bytesRead == 4
                    && header[0] == 0x25 && header[1] == 0x50
                    && header[2] == 0x44 && header[3] == 0x46;
                if (!looksLikePdf)
                {
                    return "This file does not look like a valid PDF.";
                }
            }

            return null;
        }
    }
}