import { mount } from 'svelte';
import '../sidepanel/app.css';
import App from '../sidepanel/App.svelte';

const app = mount(App, {
  target: document.getElementById('app')!
});

export default app;
