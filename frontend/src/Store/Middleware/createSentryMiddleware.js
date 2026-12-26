// The original project reported errors of the web interface to its own
// Sentry server. This fork has no such service, so nothing is sent.
export default function createSentryMiddleware() {
  return undefined;
}
