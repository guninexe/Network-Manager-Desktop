# Network Manager Desktop v2.2.9 — Compile Fix

Виправлено CS0160 у MainForm.cs: спочатку catch(ObjectDisposedException), потім catch(InvalidOperationException), оскільки ObjectDisposedException успадковує InvalidOperationException. Інша логіка v2.2.8 не змінена.

Збірка на Windows/.NET 8 у цьому середовищі не виконувалась.
