// Adds the work-in-progress banner to every page of the site (plan section 11.3, ADR-0051). The modern template of DocFX loads this file after its own, and its default export
// carries the hooks of the template. Remove the banner at the v1.0 launch.
export default {
  start: () => {
    const banner = document.createElement('div');
    banner.className = 'wip-banner';
    banner.setAttribute('role', 'note');
    banner.textContent =
      'Work in progress: this project is built in phases, and this site describes the state after Phase 1 (v0.1.0). A page that names a later phase describes planned work.';
    document.body.prepend(banner);
  },
};
