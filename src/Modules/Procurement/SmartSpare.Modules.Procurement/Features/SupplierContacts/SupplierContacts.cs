using System.ComponentModel;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Domain.Suppliers;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Infrastructure.Queries;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Procurement.Features.SupplierContacts;

internal static class ContactErrors
{
    public static readonly Error SupplierNotFound = Error.NotFound("Procurement.SupplierNotFound", "The supplier does not exist.");

    public static readonly Error NotFound = Error.NotFound("Procurement.ContactNotFound", "The supplier has no such contact.");
}

internal sealed record ListSupplierContactsQuery(int SupplierId) : IQuery<IReadOnlyList<SupplierContactDto>>;

internal sealed record AddSupplierContactCommand(int SupplierId, SupplierContactWrite Request) : ICommand<SupplierContactDto>;

internal sealed class AddSupplierContactCommandValidator : AbstractValidator<AddSupplierContactCommand>
{
    public AddSupplierContactCommandValidator() => RuleFor(c => c.Request).SetValidator(new SupplierContactWriteValidator());
}

internal sealed record ChangeSupplierContactCommand(int SupplierId, long ContactId, SupplierContactWrite Request, uint? Version) : ICommand<SupplierContactDto>;

internal sealed class ChangeSupplierContactCommandValidator : AbstractValidator<ChangeSupplierContactCommand>
{
    public ChangeSupplierContactCommandValidator() => RuleFor(c => c.Request).SetValidator(new SupplierContactWriteValidator());
}

internal sealed record AnonymiseSupplierContactCommand(int SupplierId, long ContactId) : ICommand<SupplierContactDto>;

/// <summary>
/// The contact persons of a supplier (PR 7k2, ADR 0030 decision 7). They are personal data: the audit trail leaves the
/// personal columns out, no event carries them, and anonymising erases them while the row stays. An anonymised contact
/// cannot be changed (the database refuses it too, SS503). Contacts of an archived supplier stay readable but are not
/// added to (SS500). Without <see cref="Permissions.Procurement.Supplier.ViewPersonalData"/> a contact is masked by the one
/// rule (name as initials, job title, e-mail, phone and note hidden; STAGE_7_PLAN 14.7), and adding or changing one is
/// refused, in the API and the database.
/// </summary>
internal sealed class SupplierContactHandler(
    ProcurementDbContext db, IUnitOfWork<ProcurementDbContext> unitOfWork, SupplierContactFunctions functions, ICurrentUser user)
    : IQueryHandler<ListSupplierContactsQuery, IReadOnlyList<SupplierContactDto>>,
      ICommandHandler<AddSupplierContactCommand, SupplierContactDto>,
      ICommandHandler<ChangeSupplierContactCommand, SupplierContactDto>,
      ICommandHandler<AnonymiseSupplierContactCommand, SupplierContactDto>
{
    public async Task<Result<IReadOnlyList<SupplierContactDto>>> Handle(ListSupplierContactsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await db.Set<Supplier>().AsNoTracking().AnyAsync(s => s.Id == query.SupplierId, cancellationToken).ConfigureAwait(false))
        {
            return ContactErrors.SupplierNotFound;
        }

        // Ordered on the entity, before the projection: EF cannot translate an ordering on the constructed record.
        var contacts = await db.Set<SupplierContact>().AsNoTracking().Where(c => c.SupplierId == query.SupplierId)
            .OrderBy(c => c.AnonymisedAt != null).ThenBy(c => c.FullName).Select(Projection)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return contacts.Select(Present).ToList();
    }

    public async Task<Result<SupplierContactDto>> Handle(AddSupplierContactCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (Masked)
        {
            return CatalogErrors.PersonalDataRequired;
        }

        var archived = await db.Set<Supplier>().AsNoTracking().Where(s => s.Id == command.SupplierId).Select(s => (bool?)s.IsArchived)
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (archived is null)
        {
            return ContactErrors.SupplierNotFound;
        }

        if (archived.Value)
        {
            return CatalogErrors.Archived("supplier");
        }

        var created = SupplierContact.Create(command.SupplierId, Details(command.Request));
        if (created.IsFailure)
        {
            return created.Error;
        }

        db.Add(created.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DtoAsync(created.Value.Id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<SupplierContactDto>> Handle(ChangeSupplierContactCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (Masked)
        {
            return CatalogErrors.PersonalDataRequired;
        }

        if (command.Version is null)
        {
            return CatalogErrors.VersionRequired;
        }

        var contact = await db.Set<SupplierContact>()
            .SingleOrDefaultAsync(c => c.Id == command.ContactId && c.SupplierId == command.SupplierId, cancellationToken).ConfigureAwait(false);
        if (contact is null)
        {
            return ContactErrors.NotFound;
        }

        db.Entry(contact).Property<uint>("xmin").OriginalValue = command.Version.Value;
        var changed = contact.Change(Details(command.Request));
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        db.Entry(contact).Property<DateTimeOffset>("updated_at").IsModified = true;   // checks If-Match and gives a new version even if nothing changed
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DtoAsync(contact.Id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<SupplierContactDto>> Handle(AnonymiseSupplierContactCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await db.Set<SupplierContact>().AsNoTracking()
                .AnyAsync(c => c.Id == command.ContactId && c.SupplierId == command.SupplierId, cancellationToken).ConfigureAwait(false))
        {
            return ContactErrors.NotFound;
        }

        await functions.AnonymiseAsync(command.ContactId, cancellationToken).ConfigureAwait(false);
        return await DtoAsync(command.ContactId, cancellationToken).ConfigureAwait(false);
    }

    private static ContactDetails Details(SupplierContactWrite write) => new(write.FullName, write.JobTitle, write.Email, write.Phone, write.Note);

    private async Task<SupplierContactDto> DtoAsync(long id, CancellationToken cancellationToken) =>
        Present(await Dtos(c => c.Id == id).SingleAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>Whether the caller sees contacts masked (no <see cref="Permissions.Procurement.Supplier.ViewPersonalData"/>).</summary>
    private bool Masked => !user.Permissions.Contains(Permissions.Procurement.Supplier.ViewPersonalData);

    private SupplierContactDto Present(SupplierContactDto contact) => Masked ? Mask(contact) : contact;

    /// <summary>A contact by the one masking rule (STAGE_7_PLAN 14.7): initials, everything else hidden.</summary>
    public static SupplierContactDto Mask(SupplierContactDto contact)
    {
        ArgumentNullException.ThrowIfNull(contact);
        return contact with { FullName = PersonalData.MaskName(contact.FullName) ?? string.Empty, JobTitle = null, Email = null, Phone = null, Note = null, Masked = true };
    }

    private static readonly System.Linq.Expressions.Expression<Func<SupplierContact, SupplierContactDto>> Projection = c => new SupplierContactDto(
        c.Id, c.SupplierId, c.FullName, c.JobTitle, c.Email, c.Phone, c.Note, c.AnonymisedAt, Versions.Format(EF.Property<uint>(c, "xmin")), false);

    private IQueryable<SupplierContactDto> Dtos(System.Linq.Expressions.Expression<Func<SupplierContact, bool>> filter) =>
        db.Set<SupplierContact>().AsNoTracking().Where(filter).Select(Projection);
}

/// <summary>The contact endpoints under <c>/api/v1/procurement/suppliers/{id}/contacts</c> (PR 7k2).</summary>
internal static class SupplierContactEndpoints
{
    private static readonly SupplierContactDto Example = new(1, 1, "Anna Muster", "Key account manager", "anna.muster@claas-parts.example", "+49 5247 120", null, null, "8120");

    private static readonly SupplierContactWrite WriteExample = new("Anna Muster", "Key account manager", "anna.muster@claas-parts.example", "+49 5247 120", null);

    private const string Rules =
        " Contacts are personal data (GDPR): the audit trail leaves their personal columns out and no event carries them. Without "
        + "Procurement.Supplier.ViewPersonalData (default: administrators, brand managers, inventory planners) a contact is masked: the name as initials "
        + "(J. P.), job title, e-mail, phone and note hidden (masked true). Permission Procurement.Supplier.View to read; Procurement.Supplier.Edit with "
        + ".ViewPersonalData to add or change (403 Catalog.PersonalDataRequired without it; default: the Administrator); the database checks the same (SS301).";

    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/suppliers/{id:int}/contacts", async (
                [Description("Supplier id.")] int id, IQueryHandler<ListSupplierContactsQuery, IReadOnlyList<SupplierContactDto>> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new ListSupplierContactsQuery(id), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.Supplier.View)
            .WithTags("Suppliers")
            .WithName("ListSupplierContacts")
            .WithSummary("Lists the contact persons of a supplier.")
            .WithDescription("By name; anonymised contacts last." + Rules)
            .Produces<IReadOnlyList<SupplierContactDto>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithResponseExample(StatusCodes.Status200OK, new[] { Example })
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(ContactErrors.SupplierNotFound));

        v1.MapPost("/suppliers/{id:int}/contacts", async (
                [Description("Supplier id.")] int id, SupplierContactWrite request,
                ICommandHandler<AddSupplierContactCommand, SupplierContactDto> handler, CancellationToken cancellationToken) =>
            {
                var result = await handler.Handle(new AddSupplierContactCommand(id, request), cancellationToken).ConfigureAwait(false);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/procurement/suppliers/{id}/contacts/{result.Value.Id}", result.Value)
                    : result.Error.ToProblem();
            })
            .RequireAuthorization(Permissions.Procurement.Supplier.Edit)
            .WithTags("Suppliers")
            .WithName("AddSupplierContact")
            .WithSummary("Adds a contact person to a supplier.")
            .WithDescription("An archived supplier gets no new contacts (422 SS500)." + Rules)
            .Accepts<SupplierContactWrite>("application/json")
            .Produces<SupplierContactDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithRequestExample(WriteExample)
            .WithResponseExample(StatusCodes.Status201Created, Example)
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(ContactErrors.SupplierNotFound))
            .WithResponseExample(StatusCodes.Status422UnprocessableEntity, OpenApiConventions.Problem(CatalogErrors.Archived("supplier")));

        v1.MapPut("/suppliers/{id:int}/contacts/{contactId:long}", async (
                [Description("Supplier id.")] int id, [Description("Contact id.")] long contactId, SupplierContactWrite request,
                [Description("The version read, as its ETag.")][FromHeader(Name = "If-Match")] string? ifMatch,
                ICommandHandler<ChangeSupplierContactCommand, SupplierContactDto> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new ChangeSupplierContactCommand(id, contactId, request, Versions.Parse(ifMatch)), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.Supplier.Edit)
            .WithTags("Suppliers")
            .WithName("ChangeSupplierContact")
            .WithSummary("Changes a contact person.")
            .WithDescription("Needs If-Match (missing: 400 Catalog.VersionRequired; stale: 409). An anonymised contact cannot be changed (422 Procurement.ContactAnonymised)." + Rules)
            .Accepts<SupplierContactWrite>("application/json")
            .Produces<SupplierContactDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithRequestExample(WriteExample)
            .WithResponseExample(StatusCodes.Status200OK, Example)
            .WithResponseExample(StatusCodes.Status422UnprocessableEntity, OpenApiConventions.Problem(SupplierContact.Anonymised));

        v1.MapPost("/suppliers/{id:int}/contacts/{contactId:long}/anonymise", async (
                [Description("Supplier id.")] int id, [Description("Contact id.")] long contactId,
                ICommandHandler<AnonymiseSupplierContactCommand, SupplierContactDto> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new AnonymiseSupplierContactCommand(id, contactId), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.Supplier.Edit)
            .WithTags("Suppliers")
            .WithName("AnonymiseSupplierContact")
            .WithSummary("Erases the personal data of a contact person (GDPR Art. 17).")
            .WithDescription("The name becomes 'Anonymised Contact' and the job title, e-mail, phone and note are erased; the row stays for history. "
                + "Repeating it changes nothing." + Rules)
            .Produces<SupplierContactDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithResponseExample(StatusCodes.Status200OK, Example with
            {
                FullName = SupplierContact.AnonymisedName,
                JobTitle = null,
                Email = null,
                Phone = null,
                AnonymisedAt = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero),
            })
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(ContactErrors.NotFound));
    }
}
