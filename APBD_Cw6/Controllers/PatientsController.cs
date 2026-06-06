using APBD_Cw6.DTOs;

namespace APBD_Cw6.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

[ApiController]
[Route("api/[controller]")]
public class PatientsController : ControllerBase
{
    private readonly HospitalDbContext _context;
    
    public PatientsController(HospitalDbContext context)
    {
        _context = context;
    }

    [HttpGet]
    public async Task<IActionResult> GetPatients([FromQuery] string? search)
    {
        var query = _context.Patients
            .Include(p => p.Admissions)
            .ThenInclude(a => a.Ward)
            .Include(p => p.BedAssignments)
            .ThenInclude(ba => ba.Bed)
            .ThenInclude(b => b.BedType)
            .Include(p => p.BedAssignments)
            .ThenInclude(ba => ba.Bed)
            .ThenInclude(b => b.Room)
            .ThenInclude(r => r.Ward)
            .AsQueryable();

        if (!string.IsNullOrEmpty(search))
        {
            query = query.Where(p =>
                EF.Functions.Like(p.FirstName, $"%{search}%") ||
                EF.Functions.Like(p.LastName, $"%{search}%"));
        }
        
        var patients = await query.Select(p => new
        {
            pesel = p.Pesel,
            firsName = p.FirstName,
            lastName = p.LastName,
            age = p.Age,
            sex = p.Sex ? "Male" : "Female",
            admissions = p.Admissions.Select(a => new
            {
                id = a.Id,
                admissionDate = a.AdmissionDate,
                dischargeDate = a.DischargeDate,
                ward = new
                {
                    id = a.Ward.Id,
                    name = a.Ward.Name,
                    description = a.Ward.Description,
                }
                
            }),
            bedAssignments = p.BedAssignments.Select(ba => new
            {
                id = ba.Id,
                from = ba.From,
                to = ba.To,
                bed = new
                {
                    id = ba.Bed.Id,
                    bedType = new
                    {
                        id = ba.Bed.BedType.Id,
                        name = ba.Bed.BedType.Name,
                        description = ba.Bed.BedType.Description,
                    },
                    room = new
                    {
                        id =  ba.Bed.Room.Id,
                        hasTv =  ba.Bed.Room.HasTv,
                        ward = new
                        {
                            id = ba.Bed.Room.Ward.Id,
                            name = ba.Bed.Room.Ward.Name,
                            description = ba.Bed.Room.Ward.Description,
                        }
                    }
                }
            })
        }).ToListAsync();
        
        return Ok(patients);
    }

    [HttpPost("{pesel}/bedassignments")]
    public async Task<IActionResult> AssignBed(string pesel, [FromBody] BedAssignmentRequestDto request)
    {
        var patientExists = await _context.Patients.AnyAsync(p => p.Pesel == pesel);
        if (!patientExists)
        {
            return NotFound("Podany pacjent nie istnieje w bazie");
        }
        
        var availableBed = await _context.Beds
            .Include(b => b.Room)
            .ThenInclude(r => r.Ward)
            .Include(b => b.BedType)
            .Where(b => b.BedType.Name == request.BedType && b.Room.Ward.Name == request.Ward)
            .Where(b => !b.BedAssignments.Any(ba =>
                (request.To == null || ba.From < request.To) &&
                (ba.To == null || request.To > ba.From)
                )).FirstOrDefaultAsync();

        if (availableBed == null)
        {
            return NotFound($"Nie znaleziono wolnego łóżka typu '{request.BedType}' na oddziale '{request.Ward}' we wskazanym okresie czasu.");
        }

        var newAssignment = new BedAssignment
        {
            PatientPesel = pesel,
            BedId = availableBed.Id,
            From = request.From,
            To = request.To,
        };

        _context.BedAssignments.Add(newAssignment);
        await _context.SaveChangesAsync();
        
        return Created(string.Empty, newAssignment);
    }
}