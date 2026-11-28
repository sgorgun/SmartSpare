using System.Text.RegularExpressions;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Procurement.Domain.Suppliers;

/// <summary>
/// A contact person of a supplier (<c>procurement.supplier_contact</c>, ADR 0030 decision 7): name, job title, e-mail and
/// phone are personal data. The audit trail leaves them out, no event carries them, and
/// <c>procurement.anonymise_supplier_contact</c> erases them while the row stays for history. An anonymised contact is
/// never changed again.
/// </summary>
internal sealed partial class SupplierContact
{
    public const string AnonymisedName = "Anonymised Contact";

    public static readonly Error InvalidName = Error.Validation("Procurement.InvalidContactName", "The contact's name has 1 to 150 characters.");

    public static readonly Error InvalidEmail = Error.Validation("Procurement.InvalidContactEmail", "The contact's e-mail is an address, e.g. name@supplier.example.");

    public static readonly Error InvalidPhone = Error.Validation("Procurement.InvalidContactPhone", "The phone number has up to 30 digits, spaces and + ( ) - characters.");

    public static readonly Error Anonymised = Error.BusinessRule("Procurement.ContactAnonymised", "The contact was anonymised and cannot be changed.");

    private SupplierContact()
    {
        FullName = null!;
    }

    private SupplierContact(int supplierId, ContactDetails details)
    {
        SupplierId = supplierId;
        FullName = details.FullName;
        Apply(details);
    }

    public long Id { get; private set; }

    public int SupplierId { get; private set; }

    public string FullName { get; private set; }

    public string? JobTitle { get; private set; }

    public string? Email { get; private set; }

    public string? Phone { get; private set; }

    public string? Note { get; private set; }

    public DateTimeOffset? AnonymisedAt { get; private set; }

    public static Result<SupplierContact> Create(int supplierId, ContactDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        var checkedDetails = Check(details);
        return checkedDetails.IsFailure ? checkedDetails.Error : new SupplierContact(supplierId, checkedDetails.Value);
    }

    /// <summary>Changes the contact's details; <see langword="true"/> if anything changed.</summary>
    public Result<bool> Change(ContactDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        if (AnonymisedAt is not null)
        {
            return Anonymised;
        }

        var checkedDetails = Check(details);
        if (checkedDetails.IsFailure)
        {
            return checkedDetails.Error;
        }

        var next = checkedDetails.Value;
        var changed = FullName != next.FullName || JobTitle != next.JobTitle || Email != next.Email || Phone != next.Phone || Note != next.Note;
        Apply(next);
        return changed;
    }

    private static Result<ContactDetails> Check(ContactDetails details)
    {
        var name = details.FullName?.Trim() ?? string.Empty;
        if (name.Length is 0 or > 150)
        {
            return InvalidName;
        }

        var email = Blank(details.Email);
        if (email is not null && (email.Length > 200 || !EmailPattern().IsMatch(email)))
        {
            return InvalidEmail;
        }

        var phone = Blank(details.Phone);
        if (phone is not null && !PhonePattern().IsMatch(phone))
        {
            return InvalidPhone;
        }

        var title = Blank(details.JobTitle);
        var note = Blank(details.Note);
        return details with
        {
            FullName = name,
            JobTitle = title is { Length: > 100 } ? title[..100] : title,
            Email = email,
            Phone = phone,
            Note = note is { Length: > 500 } ? note[..500] : note,
        };
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private void Apply(ContactDetails details)
    {
        FullName = details.FullName;
        JobTitle = details.JobTitle;
        Email = details.Email;
        Phone = details.Phone;
        Note = details.Note;
    }

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.CultureInvariant)]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"^[0-9 +()\-]{3,30}$", RegexOptions.CultureInvariant)]
    private static partial Regex PhonePattern();
}

/// <summary>The details of a contact person.</summary>
internal sealed record ContactDetails(string FullName, string? JobTitle, string? Email, string? Phone, string? Note);
