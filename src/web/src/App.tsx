import { FormEvent, useEffect, useState } from "react";
import { formatBytes } from "./format";

type Workspace = { id: string; name: string; createdAt: string };
type Member = { id: string; email: string; fullName: string; role: string; createdAt: string; lastLoginAt?: string | null };
type AuditEvent = { id: string; action: string; entityType: string; entityId?: string | null; details?: string | null; createdAt: string };
type Session = { accessToken: string; expiresAt: string; refreshToken: string; refreshTokenExpiresAt: string; email: string; fullName: string; role: string; tenantId: string };
type AnalyticsSummary = { members: number; workspaces: number; pendingInvitations: number; files: number; storageBytes: number; eventsLast30Days: number; planKey: string; subscriptionStatus: string; currentPeriodEnd?: string | null; dailyUsage: Array<{ date: string; workspacesCreated: number; membersJoined: number; filesUploaded: number; fileBytes: number }> };
type StoredFile = { id: string; originalName: string; contentType: string; sizeBytes: number; sha256: string; createdAt: string };
type BillingPlan = { key: string; name: string; description: string; priceLabel: string; maxMembers: number; maxWorkspaces: number; storageBytes: number };
type BillingOverview = { planKey: string; status: string; stripeCustomerId?: string | null; currentPeriodEnd?: string | null; cancelAtPeriodEnd: boolean };
type AuthMode = "login" | "register" | "forgot" | "reset" | "invite";
const API = import.meta.env.VITE_API_URL ?? "http://localhost:8080";

export default function App() {
  const [session, setSession] = useState<Session | null>(() => {
    try {
      const ssoPayload = new URLSearchParams(window.location.hash.slice(1)).get("sso");
      if (ssoPayload) {
        const normalized = ssoPayload.replace(/-/g, "+").replace(/_/g, "/");
        const binary = atob(normalized.padEnd(Math.ceil(normalized.length / 4) * 4, "="));
        const bytes = Uint8Array.from(binary, character => character.charCodeAt(0));
        const ssoSession = JSON.parse(new TextDecoder().decode(bytes)) as Session;
        sessionStorage.setItem("saas-session", JSON.stringify(ssoSession));
        window.history.replaceState({}, document.title, window.location.pathname + window.location.search);
        return ssoSession;
      }
      const raw = sessionStorage.getItem("saas-session");
      return raw ? JSON.parse(raw) as Session : null;
    } catch {
      sessionStorage.removeItem("saas-session");
      return null;
    }
  });
  const [mode, setMode] = useState<AuthMode>(() => {
    const params = new URLSearchParams(window.location.search);
    if (params.has("reset")) return "reset";
    if (params.has("invite")) return "invite";
    return "login";
  });
  const [flowToken] = useState(() => {
    const params = new URLSearchParams(window.location.search);
    return params.get("reset") ?? params.get("invite") ?? "";
  });
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [fullName, setFullName] = useState("");
  const [tenantName, setTenantName] = useState("");
  const [inviteRole, setInviteRole] = useState("Member");
  const [inviteEmail, setInviteEmail] = useState("");
  const [organizationName, setOrganizationName] = useState("");
  const [workspaces, setWorkspaces] = useState<Workspace[]>([]);
  const [members, setMembers] = useState<Member[]>([]);
  const [audit, setAudit] = useState<AuditEvent[]>([]);
  const [analytics, setAnalytics] = useState<AnalyticsSummary | null>(null);
  const [storedFiles, setStoredFiles] = useState<StoredFile[]>([]);
  const [billingPlans, setBillingPlans] = useState<BillingPlan[]>([]);
  const [billing, setBilling] = useState<BillingOverview | null>(null);
  const [uploading, setUploading] = useState(false);
  const [newWorkspace, setNewWorkspace] = useState("");
  const [editingWorkspace, setEditingWorkspace] = useState<string | null>(null);
  const [editingName, setEditingName] = useState("");
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [busy, setBusy] = useState(false);
  const [apiStatus, setApiStatus] = useState("checking");

  async function apiRequest<T>(path: string, init: RequestInit = {}, allowRefresh = true): Promise<T> {
    const headers = new Headers(init.headers);
    if (init.body && !(init.body instanceof FormData) && !headers.has("Content-Type")) headers.set("Content-Type", "application/json");
    if (session?.accessToken) headers.set("Authorization", "Bearer " + session.accessToken);
    let response = await fetch(API + path, { ...init, headers });

    if (response.status === 401 && allowRefresh && session?.refreshToken && path !== "/api/v1/auth/refresh") {
      const refreshed = await fetch(API + "/api/v1/auth/refresh", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ refreshToken: session.refreshToken })
      });
      if (refreshed.ok) {
        const nextSession = await refreshed.json() as Session;
        sessionStorage.setItem("saas-session", JSON.stringify(nextSession));
        setSession(nextSession);
        headers.set("Authorization", "Bearer " + nextSession.accessToken);
        response = await fetch(API + path, { ...init, headers });
      } else {
        sessionStorage.removeItem("saas-session");
        setSession(null);
      }
    }

    if (!response.ok) {
      const body = await response.json().catch(() => ({})) as { message?: string; title?: string };
      throw new Error(body.message ?? body.title ?? "Request failed (" + response.status + ").");
    }
    if (response.status === 204) return undefined as T;
    return await response.json() as T;
  }

  async function loadDashboard() {
    try {
      const data = await apiRequest<Workspace[]>("/api/v1/workspaces");
      setWorkspaces(data);
    } catch (e) {
      setError(e instanceof Error ? e.message : "Could not load workspaces.");
    }
    try {
      const tenant = await apiRequest<{ name: string }>("/api/v1/tenant");
      setOrganizationName(tenant.name);
    } catch {
      setOrganizationName("");
    }
    try {
      setMembers(await apiRequest<Member[]>("/api/v1/tenant/members"));
      setAudit(await apiRequest<AuditEvent[]>("/api/v1/tenant/audit?take=30"));
    } catch {
      setMembers([]);
      setAudit([]);
    }
    try { setAnalytics(await apiRequest<AnalyticsSummary>("/api/v1/analytics/summary?days=30")); } catch { setAnalytics(null); }
    try { setStoredFiles(await apiRequest<StoredFile[]>("/api/v1/files")); } catch { setStoredFiles([]); }
    try { setBilling(await apiRequest<BillingOverview>("/api/v1/tenant/billing")); } catch { setBilling(null); }
  }

  useEffect(() => {
    fetch(API + "/api/v1/billing/plans").then(response => response.ok ? response.json() as Promise<BillingPlan[]> : []).then(setBillingPlans).catch(() => setBillingPlans([]));
  }, []);

  useEffect(() => {
    const billingResult = new URLSearchParams(window.location.search).get("billing");
    if (billingResult === "success") setNotice("Payment submitted. Your plan will update after Stripe confirms the subscription.");
    if (billingResult === "cancelled") setNotice("Checkout was cancelled. No plan change was made.");
  }, []);

  useEffect(() => {
    fetch(API + "/health")
      .then(response => setApiStatus(response.ok ? "online" : "offline"))
      .catch(() => setApiStatus("offline"));
  }, []);

  useEffect(() => {
    const token = new URLSearchParams(window.location.search).get("verify");
    if (!token) return;
    setBusy(true);
    fetch(API + "/api/v1/auth/verify-email", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ token })
    }).then(async response => {
      const body = await response.json().catch(() => ({})) as { message?: string };
      if (!response.ok) throw new Error(body.message ?? "Email verification failed.");
      setNotice(body.message ?? "Email verified. You can sign in.");
      setMode("login");
      window.history.replaceState({}, document.title, window.location.pathname);
    }).catch(e => setError(e instanceof Error ? e.message : "Email verification failed."))
      .finally(() => setBusy(false));
  }, []);

  useEffect(() => {
    if (session) void loadDashboard();
  }, [session?.accessToken]);

  async function submitAuth(event: FormEvent) {
    event.preventDefault();
    setBusy(true);
    setError("");
    setNotice("");
    try {
      if (mode === "register") {
        const result = await apiRequest<{ message: string }>("/api/v1/auth/register", {
          method: "POST",
          body: JSON.stringify({ tenantName, fullName, email, password })
        });
        setNotice(result.message);
        setMode("login");
        setPassword("");
      } else if (mode === "login") {
        const result = await apiRequest<Session>("/api/v1/auth/login", {
          method: "POST",
          body: JSON.stringify({ email, password })
        });
        sessionStorage.setItem("saas-session", JSON.stringify(result));
        setSession(result);
        setPassword("");
      } else if (mode === "forgot") {
        const result = await apiRequest<{ message: string }>("/api/v1/auth/password/forgot", {
          method: "POST",
          body: JSON.stringify({ email })
        });
        setNotice(result.message);
      } else if (mode === "reset") {
        const result = await apiRequest<{ message: string }>("/api/v1/auth/password/reset", {
          method: "POST",
          body: JSON.stringify({ token: flowToken, password })
        });
        setNotice(result.message);
        setMode("login");
        setPassword("");
        window.history.replaceState({}, document.title, window.location.pathname);
      } else if (mode === "invite") {
        const result = await apiRequest<Session>("/api/v1/auth/invitations/accept", {
          method: "POST",
          body: JSON.stringify({ token: flowToken, fullName, password })
        });
        sessionStorage.setItem("saas-session", JSON.stringify(result));
        setSession(result);
        setPassword("");
        window.history.replaceState({}, document.title, window.location.pathname);
      }
    } catch (e) {
      setError(e instanceof Error ? e.message : "The request could not be completed.");
    } finally {
      setBusy(false);
    }
  }

  async function signOut() {
    if (session?.refreshToken) {
      try {
        await apiRequest("/api/v1/auth/logout", {
          method: "POST",
          body: JSON.stringify({ refreshToken: session.refreshToken })
        }, false);
      } catch {
        // Always clear the local session, even if the API is unreachable.
      }
    }
    sessionStorage.removeItem("saas-session");
    setSession(null);
    setWorkspaces([]);
    setMembers([]);
    setAudit([]);
  }

  async function createWorkspace(event: FormEvent) {
    event.preventDefault();
    if (!newWorkspace.trim()) return;
    setBusy(true);
    setError("");
    try {
      await apiRequest("/api/v1/workspaces", { method: "POST", body: JSON.stringify({ name: newWorkspace }) });
      setNewWorkspace("");
      await loadDashboard();
    } catch (e) {
      setError(e instanceof Error ? e.message : "Could not create workspace.");
    } finally {
      setBusy(false);
    }
  }

  async function updateWorkspace(event: FormEvent, id: string) {
    event.preventDefault();
    setBusy(true);
    try {
      await apiRequest("/api/v1/workspaces/" + id, { method: "PUT", body: JSON.stringify({ name: editingName }) });
      setEditingWorkspace(null);
      await loadDashboard();
    } catch (e) {
      setError(e instanceof Error ? e.message : "Could not update workspace.");
    } finally {
      setBusy(false);
    }
  }

  async function deleteWorkspace(id: string) {
    if (!window.confirm("Delete this workspace?")) return;
    try {
      await apiRequest("/api/v1/workspaces/" + id, { method: "DELETE" });
      await loadDashboard();
    } catch (e) {
      setError(e instanceof Error ? e.message : "Could not delete workspace.");
    }
  }

  async function sendInvitation(event: FormEvent) {
    event.preventDefault();
    setBusy(true);
    setError("");
    setNotice("");
    try {
      const result = await apiRequest<{ email: string; role: string; expiresAt: string }>("/api/v1/tenant/invitations", {
        method: "POST",
        body: JSON.stringify({ email: inviteEmail, role: inviteRole })
      });
      setNotice("Invitation sent to " + result.email + ". It expires in seven days.");
      setInviteEmail("");
      await loadDashboard();
    } catch (e) {
      setError(e instanceof Error ? e.message : "Could not send invitation.");
    } finally {
      setBusy(false);
    }
  }

  async function changeRole(memberId: string, role: string) {
    try {
      await apiRequest("/api/v1/tenant/members/" + memberId + "/role", {
        method: "PUT",
        body: JSON.stringify({ role })
      });
      await loadDashboard();
    } catch (e) {
      setError(e instanceof Error ? e.message : "Could not update member role.");
    }
  }

  async function removeMember(memberId: string) {
    if (!window.confirm("Remove this member from the organization?")) return;
    try {
      await apiRequest("/api/v1/tenant/members/" + memberId, { method: "DELETE" });
      await loadDashboard();
    } catch (e) {
      setError(e instanceof Error ? e.message : "Could not remove member.");
    }
  }

  async function renameOrganization(event: FormEvent) {
    event.preventDefault();
    try {
      await apiRequest("/api/v1/tenant", { method: "PATCH", body: JSON.stringify({ name: organizationName }) });
      setNotice("Organization settings saved.");
      await loadDashboard();
    } catch (e) {
      setError(e instanceof Error ? e.message : "Could not update organization.");
    }
  }

  async function startCheckout(planKey: string) {
    setBusy(true);
    setError("");
    try {
      const result = await apiRequest<{ url: string }>("/api/v1/tenant/billing/checkout", {
        method: "POST", body: JSON.stringify({ planKey })
      });
      window.location.assign(result.url);
    } catch (e) {
      setError(e instanceof Error ? e.message : "Could not start checkout.");
      setBusy(false);
    }
  }

  async function openBillingPortal() {
    setBusy(true);
    setError("");
    try {
      const result = await apiRequest<{ url: string }>("/api/v1/tenant/billing/portal", { method: "POST" });
      window.location.assign(result.url);
    } catch (e) {
      setError(e instanceof Error ? e.message : "Could not open billing settings.");
      setBusy(false);
    }
  }

  async function uploadSelectedFile(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const input = event.currentTarget.elements.namedItem("file") as HTMLInputElement | null;
    const file = input?.files?.[0];
    if (!file) return;
    const form = new FormData();
    form.append("file", file);
    setUploading(true);
    setError("");
    try {
      await apiRequest<StoredFile>("/api/v1/files", { method: "POST", body: form });
      if (input) input.value = "";
      setNotice("File uploaded successfully.");
      setStoredFiles(await apiRequest<StoredFile[]>("/api/v1/files"));
      setAnalytics(await apiRequest<AnalyticsSummary>("/api/v1/analytics/summary?days=30"));
    } catch (e) {
      setError(e instanceof Error ? e.message : "File upload failed.");
    } finally {
      setUploading(false);
    }
  }

  async function downloadStoredFile(file: StoredFile) {
    try {
      let accessToken = session?.accessToken ?? "";
      let response = await fetch(API + "/api/v1/files/" + file.id, {
        headers: { Authorization: "Bearer " + accessToken }
      });
      if (response.status === 401 && session?.refreshToken) {
        const refreshed = await fetch(API + "/api/v1/auth/refresh", {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({ refreshToken: session.refreshToken })
        });
        if (!refreshed.ok) throw new Error("Your session expired. Please sign in again.");
        const nextSession = await refreshed.json() as Session;
        sessionStorage.setItem("saas-session", JSON.stringify(nextSession));
        setSession(nextSession);
        accessToken = nextSession.accessToken;
        response = await fetch(API + "/api/v1/files/" + file.id, {
          headers: { Authorization: "Bearer " + accessToken }
        });
      }
      if (!response.ok) throw new Error("Download failed.");
      const objectUrl = URL.createObjectURL(await response.blob());
      const anchor = document.createElement("a");
      anchor.href = objectUrl;
      anchor.download = file.originalName;
      document.body.appendChild(anchor);
      anchor.click();
      anchor.remove();
      window.setTimeout(() => URL.revokeObjectURL(objectUrl), 1000);
    } catch (e) {
      setError(e instanceof Error ? e.message : "Could not download the file.");
    }
  }

  async function deleteStoredFile(file: StoredFile) {
    if (!window.confirm("Delete " + file.originalName + "?")) return;
    try {
      await apiRequest("/api/v1/files/" + file.id, { method: "DELETE" });
      setStoredFiles(await apiRequest<StoredFile[]>("/api/v1/files"));
      setAnalytics(await apiRequest<AnalyticsSummary>("/api/v1/analytics/summary?days=30"));
      setNotice("File deleted.");
    } catch (e) {
      setError(e instanceof Error ? e.message : "Could not delete the file.");
    }
  }

  async function resendVerification() {
    if (!email.trim()) {
      setError("Enter your email address first.");
      return;
    }
    setBusy(true);
    setError("");
    setNotice("");
    try {
      const result = await apiRequest<{ message: string }>("/api/v1/auth/resend-verification", {
        method: "POST", body: JSON.stringify({ email })
      });
      setNotice(result.message);
    } catch (e) {
      setError(e instanceof Error ? e.message : "Could not request another verification email.");
    } finally {
      setBusy(false);
    }
  }

  function switchMode(next: AuthMode) {
    setMode(next);
    setError("");
    setNotice("");
  }

  if (!session) {
    const title = mode === "register" ? "Create your organization" :
      mode === "forgot" ? "Reset your password" :
      mode === "reset" ? "Choose a new password" :
      mode === "invite" ? "Accept your invitation" : "Welcome back";
    const submitLabel = mode === "register" ? "Create organization" :
      mode === "forgot" ? "Send reset link" :
      mode === "reset" ? "Update password" :
      mode === "invite" ? "Join organization" : "Sign in";

    return <main className="auth-shell">
      <section className="auth-brand">
        <div className="brand"><span className="brand-mark">N</span><span>northstar</span></div>
        <div className="auth-intro">
          <span className="eyebrow">ENTERPRISE WORKSPACE PLATFORM</span>
          <h1>One secure home for your organization's work.</h1>
          <p>Organize teams and workspaces with tenant-aware access controls.</p>
          <div className="auth-points"><span>01 / Organization isolation</span><span>02 / Role-based permissions</span><span>03 / Secure account lifecycle</span></div>
        </div>
        <small className="auth-foot">Northstar Enterprise · Multi-tenant SaaS</small>
      </section>
      <section className="auth-main">
        <div className="auth-card">
          <div className="auth-heading">
            <span className="eyebrow">{mode === "invite" ? "TEAM INVITATION" : mode === "reset" ? "ACCOUNT SECURITY" : "YOUR WORKSPACE"}</span>
            <h2>{title}</h2>
            <p>{mode === "register" ? "Start by creating your organization and Owner account." :
              mode === "forgot" ? "Enter your account email and we'll send a reset link." :
              mode === "reset" ? "Use a strong password with at least 12 characters." :
              mode === "invite" ? "Complete your account to join the invited organization." :
              "Sign in to manage your organization's workspaces."}</p>
          </div>
          {notice && <div className="notice">{notice}</div>}
          {error && <div className="error">{error}</div>}
          <form onSubmit={submitAuth}>
            {mode === "register" && <>
              <label>Organization name<input required maxLength={120} value={tenantName} onChange={e => setTenantName(e.target.value)} placeholder="Acme Inc." /></label>
              <label>Your full name<input required maxLength={120} value={fullName} onChange={e => setFullName(e.target.value)} placeholder="Alex Morgan" /></label>
              <label>Email address<input type="email" required maxLength={254} value={email} onChange={e => setEmail(e.target.value)} placeholder="you@company.com" /></label>
              <label>Password<input type="password" required minLength={12} value={password} onChange={e => setPassword(e.target.value)} placeholder="At least 12 characters" /></label>
            </>}
            {mode === "login" && <>
              <label>Email address<input type="email" required value={email} onChange={e => setEmail(e.target.value)} placeholder="you@company.com" /></label>
              <label>Password<input type="password" required value={password} onChange={e => setPassword(e.target.value)} placeholder="Your password" /></label>
              <div className="auth-links"><button type="button" className="text-action" onClick={() => switchMode("forgot")}>Forgot password?</button><button type="button" className="text-action" onClick={() => void resendVerification()}>Resend verification email</button></div>
            </>}
            {(mode === "forgot") && <label>Email address<input type="email" required value={email} onChange={e => setEmail(e.target.value)} placeholder="you@company.com" /></label>}
            {(mode === "reset" || mode === "invite") && <>
              {mode === "invite" && <label>Your full name<input required maxLength={120} value={fullName} onChange={e => setFullName(e.target.value)} placeholder="Alex Morgan" /></label>}
              <label>New password<input type="password" required minLength={12} value={password} onChange={e => setPassword(e.target.value)} placeholder="At least 12 characters" /></label>
            </>}
            <button className="primary full-width" disabled={busy || ((mode === "reset" || mode === "invite") && !flowToken)}>{busy ? "Please wait..." : submitLabel}</button>
          </form>
              {mode === "login" && import.meta.env.VITE_SSO_ENABLED === "true" && <button type="button" className="secondary full-width sso-button" onClick={() => window.location.assign(API + "/api/v1/auth/sso/start")}>Continue with Single Sign-On</button>}
          <div className="auth-switch">
            {(mode === "login" || mode === "forgot") && <span>Don't have an organization? <button onClick={() => switchMode("register")}>Create one</button></span>}
            {(mode === "register" || mode === "forgot" || mode === "reset") && <span>Already have an account? <button onClick={() => switchMode("login")}>Sign in</button></span>}
            {mode === "invite" && <span>Already a member? <button onClick={() => switchMode("login")}>Sign in</button></span>}
          </div>
          <div className="auth-api"><i className={apiStatus} />API {apiStatus}</div>
        </div>
      </section>
    </main>;
  }

  return <main className="app-shell">
    <aside className="sidebar">
      <div className="brand"><span className="brand-mark">N</span><span>northstar</span></div>
      <p className="nav-label">WORKSPACE</p>
      <a className="nav-item active" href="#overview">◫ <span>Overview</span></a>
      <a className="nav-item" href="#workspaces">▦ <span>Workspaces</span></a>
      <a className="nav-item" href="#members">♙ <span>Members</span></a>
      <a className="nav-item" href="#analytics">▥ <span>Analytics</span></a>
      <a className="nav-item" href="#billing">◇ <span>Billing</span></a>
      <a className="nav-item" href="#files">▤ <span>Files</span></a>
      <a className="nav-item" href="#activity">◷ <span>Activity</span></a>
      <div className="sidebar-bottom"><div className="avatar">{session.fullName.slice(0, 2).toUpperCase()}</div><div><strong>{session.fullName}</strong><small>{session.role}</small></div></div>
    </aside>
    <section className="content">
      <header className="topbar" id="overview">
        <div><span className="eyebrow">NORTHSTAR / ORGANIZATION</span><h1>Welcome, {session.fullName.split(" ")[0]}.</h1><p>Manage your team's workspaces, access, and organization.</p></div>
        <div className="top-actions"><div className="status"><i className={apiStatus} />API {apiStatus}</div><button className="secondary" onClick={signOut}>Sign out</button></div>
      </header>
      {notice && <div className="notice page-notice">{notice}</div>}
      {error && <div className="error page-notice">{error}</div>}

      <section className="metrics">
        <article className="metric"><span>Organization</span><strong className="metric-text">{organizationName || "—"}</strong><small>{session.role} access</small></article>
        <article className="metric"><span>Organization ID</span><strong className="metric-id">{session.tenantId.slice(0, 8)}…</strong><small>Tenant-scoped account</small></article>
        <article className="metric"><span>Workspaces</span><strong>{workspaces.length}</strong><small>In this organization</small></article>
        <article className="metric"><span>Members</span><strong>{members.length || "—"}</strong><small>Active accounts</small></article>
      </section>

      {analytics && <section className="metrics analytics-metrics">
        <article className="metric"><span>Pending invitations</span><strong>{analytics.pendingInvitations}</strong><small>Awaiting acceptance</small></article>
        <article className="metric"><span>Files stored</span><strong>{analytics.files}</strong><small>{(analytics.storageBytes / (1024 * 1024)).toFixed(1)} MB used</small></article>
        <article className="metric"><span>Events (30 days)</span><strong>{analytics.eventsLast30Days}</strong><small>Organization activity</small></article>
        <article className="metric"><span>Current plan</span><strong className="metric-text">{analytics.planKey.toUpperCase()}</strong><small>{analytics.subscriptionStatus}</small></article>
      </section>}

      <section className="panel" id="analytics">
        <div className="panel-heading"><div><h2>Usage analytics</h2><p>Daily organization activity over the latest 30 days.</p></div></div>
        {analytics?.dailyUsage?.length ? <div className="usage-grid">{analytics.dailyUsage.slice(-14).map(day => <div className="usage-day" key={day.date}><span>{new Date(day.date).toLocaleDateString(undefined, { month: "short", day: "numeric", timeZone: "UTC" })}</span><strong>{day.workspacesCreated + day.membersJoined + day.filesUploaded}</strong><small>{day.workspacesCreated} workspaces · {day.membersJoined} members · {day.filesUploaded} files</small></div>)}</div> : <div className="empty compact"><strong>Analytics will appear as your team uses the platform.</strong></div>}
      </section>

      <section className="panel" id="billing">
        <div className="panel-heading"><div><h2>Plan and billing</h2><p>Plan limits are enforced for members, workspaces and file storage.</p></div></div>
        <div className="billing-current"><div><span>Active plan</span><strong>{(billing?.planKey ?? analytics?.planKey ?? "free").toUpperCase()}</strong><small>Status: {billing?.status ?? analytics?.subscriptionStatus ?? "active"}{billing?.currentPeriodEnd ? " · Renews/ends " + new Date(billing.currentPeriodEnd).toLocaleDateString() : ""}</small></div>{session.role === "Owner" && billing?.stripeCustomerId && <button className="secondary" onClick={() => void openBillingPortal()} disabled={busy}>Manage billing</button>}</div>
        <div className="plan-grid">{billingPlans.map(plan => <article className={"plan-card " + ((billing?.planKey ?? "free") === plan.key ? "selected" : "")} key={plan.key}><span className="eyebrow">{plan.key.toUpperCase()}</span><h3>{plan.name}</h3><p>{plan.description}</p><strong>{plan.priceLabel}</strong><small>{plan.maxMembers} members · {plan.maxWorkspaces} workspaces · {(plan.storageBytes / (1024 * 1024 * 1024)).toFixed(plan.storageBytes < 1024 * 1024 * 1024 ? 2 : 0)} GB storage</small>{session.role === "Owner" && plan.key !== "free" && <button className="primary" disabled={busy || (billing?.planKey === plan.key && billing.status === "active")} onClick={() => void startCheckout(plan.key)}>{billing?.planKey === plan.key ? "Current plan" : "Choose plan"}</button>}{(billing?.planKey ?? "free") === plan.key && <span className="current-plan">Current</span>}</article>)}</div>
        <p className="billing-note">Paid checkout and subscription changes require Stripe API keys and configured price IDs. Local plan limits still apply to the Free tier.</p>
      </section>

      <section className="panel" id="files">
        <div className="panel-heading"><div><h2>File library</h2><p>Tenant-isolated documents and assets. PDF, PNG, JPG, WEBP, TXT and CSV up to 10 MB each.</p></div></div>
        <form className="upload-form" onSubmit={uploadSelectedFile}><input type="file" name="file" accept=".pdf,.png,.jpg,.jpeg,.webp,.txt,.csv" required /><button className="primary" disabled={uploading}>{uploading ? "Uploading..." : "Upload file"}</button></form>
        {storedFiles.length ? <div className="file-list">{storedFiles.map(file => <div className="file-row" key={file.id}><div className="file-icon">▤</div><div className="file-info"><strong>{file.originalName}</strong><small>{(file.sizeBytes / 1024).toFixed(1)} KB · {new Date(file.createdAt).toLocaleDateString()}</small></div><div className="row-actions"><button className="mini-action" onClick={() => void downloadStoredFile(file)}>Download</button>{["Owner", "Admin"].includes(session.role) && <button className="mini-action danger" onClick={() => void deleteStoredFile(file)}>Delete</button>}</div></div>)}</div> : <div className="empty compact"><strong>No files uploaded yet</strong></div>}
      </section>

      <section className="panel" id="workspaces">
        <div className="panel-heading"><div><h2>Your workspaces</h2><p>Workspaces are isolated within your organization.</p></div></div>
        {["Owner", "Admin"].includes(session.role) && <form className="create-form" onSubmit={createWorkspace}><input required maxLength={120} value={newWorkspace} onChange={e => setNewWorkspace(e.target.value)} placeholder="New workspace name" /><button className="primary" disabled={busy}>＋ Create workspace</button></form>}
        {workspaces.length ? <div className="workspace-list">{workspaces.map(workspace => <div className="workspace-row" key={workspace.id}>
          <span className="workspace-icon">▦</span>
          {editingWorkspace === workspace.id
            ? <form className="inline-edit" onSubmit={event => updateWorkspace(event, workspace.id)}><input required maxLength={120} value={editingName} onChange={e => setEditingName(e.target.value)} /><button className="mini-action">Save</button><button type="button" className="mini-action muted" onClick={() => setEditingWorkspace(null)}>Cancel</button></form>
            : <div className="workspace-info"><strong>{workspace.name}</strong><small>Created {new Date(workspace.createdAt).toLocaleDateString()}</small></div>}
          {["Owner", "Admin"].includes(session.role) && editingWorkspace !== workspace.id && <div className="row-actions"><button className="mini-action" onClick={() => { setEditingWorkspace(workspace.id); setEditingName(workspace.name); }}>Edit</button><button className="mini-action danger" onClick={() => void deleteWorkspace(workspace.id)}>Delete</button></div>}
        </div>)}</div> : <div className="empty"><span>▦</span><strong>No workspaces yet</strong><p>Create your first workspace to get started.</p></div>}
      </section>

      <section className="panel" id="members">
        <div className="panel-heading"><div><h2>Organization members</h2><p>Invite teammates and manage access levels.</p></div></div>
        {["Owner", "Admin"].includes(session.role) && <form className="invite-form" onSubmit={sendInvitation}><input type="email" required maxLength={254} value={inviteEmail} onChange={e => setInviteEmail(e.target.value)} placeholder="teammate@company.com" /><select value={inviteRole} onChange={e => setInviteRole(e.target.value)}><option value="Member">Member</option>{session.role === "Owner" && <option value="Admin">Admin</option>}</select><button className="primary" disabled={busy}>Send invitation</button></form>}
        {members.length ? <div className="member-list">{members.map(member => <div className="member-row" key={member.id}><div className="member-avatar">{member.fullName.slice(0, 1).toUpperCase()}</div><div className="member-info"><strong>{member.fullName}</strong><small>{member.email}</small></div><span className={"role-pill " + member.role.toLowerCase()}>{member.role}</span>{session.role === "Owner" && member.role !== "Owner" && member.id !== undefined && <div className="row-actions"><select className="role-select" value={member.role} onChange={e => void changeRole(member.id, e.target.value)}><option value="Member">Member</option><option value="Admin">Admin</option></select><button className="mini-action danger" onClick={() => void removeMember(member.id)}>Remove</button></div>}</div>)}</div> : <div className="empty compact"><strong>Member list unavailable or empty</strong><p>Owner and Admin accounts can view organization members.</p></div>}
      </section>

      {session.role === "Owner" && <section className="panel"><div className="panel-heading"><div><h2>Organization settings</h2><p>Update the name displayed for your tenant.</p></div></div><form className="create-form" onSubmit={renameOrganization}><input required maxLength={120} value={organizationName} onChange={e => setOrganizationName(e.target.value)} /><button className="primary">Save settings</button></form></section>}

      {["Owner", "Admin"].includes(session.role) && <section className="panel" id="activity"><div className="panel-heading"><div><h2>Recent activity</h2><p>Security and workspace events for this organization.</p></div></div>{audit.length ? <div className="audit-list">{audit.map(event => <div className="audit-row" key={event.id}><div><strong>{event.action.replaceAll(".", " ")}</strong><small>{event.entityType}{event.details ? " · " + event.details : ""}</small></div><time>{new Date(event.createdAt).toLocaleString()}</time></div>)}</div> : <div className="empty compact"><strong>No activity recorded yet</strong></div>}</section>}
      <footer>Northstar Enterprise · Multi-tenant SaaS workspace platform</footer>
    </section>
  </main>;
}
