// The Spondere lockup shown above the auth card: the mark beside the
// wordmark. Decorative next to the wordmark text, so the image is hidden
// from assistive technology.
export function AuthBrand() {
  return (
    <div className="auth-brand">
      <img src="/favicon.svg" alt="" className="auth-brand-mark" />
      <span className="auth-brand-name">Spondere</span>
    </div>
  );
}
