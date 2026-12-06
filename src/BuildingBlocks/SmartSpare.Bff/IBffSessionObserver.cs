namespace SmartSpare.Bff;

/// <summary>
/// Told when a browser session becomes active: after a successful sign-in, and when the web app loads with a valid session
/// (<c>GET /bff/me</c> for a signed-in user). Optional: the gateway registers one that wakes the services from zero in the
/// background (ADR 0009 amendment 4); the single host registers none. It must return at once and never fail the request.
/// </summary>
public interface IBffSessionObserver
{
    void SessionActive();
}
