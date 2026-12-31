import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { App } from './app/App';
import { QuickApp } from './app/QuickApp';
import { APP_NAME } from './brand';
import './styles/base.css';

document.title = APP_NAME;
// The shell opens the same page twice: once normally, and once as the quick search window.
const quick = new URLSearchParams(location.search).get('window') === 'quick';

createRoot(document.getElementById('root')!).render(<StrictMode>{quick ? <QuickApp /> : <App />}</StrictMode>);
