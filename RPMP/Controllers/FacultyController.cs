using Microsoft.AspNetCore.Mvc;
using RPMP.Models;

namespace RPMP.Controllers
{
    public class FacultyController : Controller
    {
        private readonly PaperRepository _paperRepository;

        public FacultyController(PaperRepository paperRepository)
        {
            _paperRepository = paperRepository;
        }

        public IActionResult PendingPapers()
        {
            string role = HttpContext.Session.GetString("UserRole");
            if (role != "Faculty")
            {
                return RedirectToAction("Login", "Account");
            }

            var papers = _paperRepository.GetPendingPapers();
            return View(papers);
        }

        [HttpPost]
        public IActionResult Review(int paperId, string status, string remarks)
        {
            string role = HttpContext.Session.GetString("UserRole");
            string userId = HttpContext.Session.GetString("UserId");

            if (role != "Faculty" || userId == null)
            {
                return RedirectToAction("Login", "Account");
            }

            _paperRepository.ReviewPaper(paperId, status, remarks, int.Parse(userId));

            return RedirectToAction("PendingPapers");
        }
    }
}