namespace SmartSpare.Bff;

/// <summary>
/// Told when a browser becomes active: when the web app loads (<c>GET /bff/me</c>, signed in or on the sign-in page) and
/// after a successful sign-in. Optional: the gateway registers one that wakes the services from zero in the background
/// (ADR 0009 amendments 4 and 5); the single host registers none. It must return at once and never fail the request.
/// </summary>
public interface IBffSessionObserver
{
    void SessionActive();
}
