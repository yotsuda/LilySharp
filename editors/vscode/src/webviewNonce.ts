// Lily# - Music notation compiler
// Copyright (C) 2025-2026 Yoshifumi Tsuda
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program.  If not, see <https://www.gnu.org/licenses/>.

import { randomBytes } from 'crypto';

/**
 * The nonce a webview page's Content-Security-Policy lets its own scripts run by: 128 bits from the
 * system's cryptographic generator, in hex. Every page of the extension takes it from here. Four
 * pages made theirs with `Math.random`, which is not made to be unguessable (external review
 * 2026-12-21, item 28).
 */
export function webviewNonce(): string {
    return randomBytes(16).toString('hex');
}
