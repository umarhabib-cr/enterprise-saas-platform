import { useEffect, useState } from "react";

type Workspace = { id: string; name: string; createdAt: string };

const metrics = [
  { label: "Active workspaces", value: "12", change: "+2 this month" },
  { label: "Team members", value: "48", change: "+8 this month" },
  { label: "Monthly activity", value: "8.4k", change: "+12.6%" },
  { label: "Service health", value: "99.98%", change: "All systems normal" }
];

export default function App() {
  const [workspaces, setWorkspaces] = useState<Workspace[]>([]);
  const [apiStatus, setApiStatus] = useState<"checking" | "online" | "offline">("checking");

  useEffect(() => {
    const api = import.meta.env.VITE_API_URL ?? "http://localhost:8080";
    fetch(`${api}/health`)
      .then(response => setApiStatus(response.ok ? "online" : "offline"))
      .catch(() => setApiStatus("offline"));
    fetch(`${api}/api/v1/workspaces`)
      .then(response => response.ok ? response.json() : [])
      .then((data: Workspace[]) => setWorkspaces(Array.isArray(data) ? data : []))
      .catch(() => setWorkspaces([]));
  }, []);

  return (
    <main className="shell">
      <aside className="sidebar">
        <div className="brand"><span className="brand-mark">N</span><span>northstar</span></div>
        <p className="nav-label">WORKSPACE</p>
        <a className="nav-item active" href="#overview">◫ <span>Overview</span></a>
        <a className="nav-item" href="#workspaces">▦ <span>Workspaces</span></a>
        <a className="nav-item" href="#team">♙ <span>Team members</span></a>
        <a className="nav-item" href="#settings">⚙ <span>Settings</span></a>
        <div className="sidebar-bottom"><div className="avatar">UH</div><div><strong>Workspace owner</strong><small>Administrator</small></div></div>
      </aside>
      <section className="content" id="overview">
        <header className="topbar"><div><span className="eyebrow">MONDAY, YOUR WORKSPACE</span><h1>Good morning.</h1><p>Here’s what’s happening across your organization.</p></div><div className="status"><i className={apiStatus} /> API {apiStatus}</div></header>
        <section className="metrics">{metrics.map(metric => <article className="metric" key={metric.label}><span>{metric.label}</span><strong>{metric.value}</strong><small>{metric.change}</small></article>)}</section>
        <section className="panel" id="workspaces">
          <div className="panel-heading"><div><h2>Your workspaces</h2><p>Manage the spaces your teams work in.</p></div><button type="button" onClick={() => window.alert("Connect an authenticated owner account to create a workspace.")}>＋ New workspace</button></div>
          {workspaces.length ? <div className="workspace-list">{workspaces.map(item => <div className="workspace-row" key={item.id}><span className="workspace-icon">▦</span><div><strong>{item.name}</strong><small>Created {new Date(item.createdAt).toLocaleDateString()}</small></div><span className="row-arrow">↗</span></div>)}</div> : <div className="empty"><span>▦</span><strong>No workspaces loaded</strong><p>Connect with an authenticated tenant to view workspace data.</p></div>}
        </section>
        <footer>Northstar Enterprise · Secure multi-tenant workspace management</footer>
      </section>
    </main>
  );
}
