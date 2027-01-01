# Constitución — TDT Online

> Reglas que solo obligan a **TDT Online**. Amplía la constitución común del submódulo
> [`constitution/`](constitution/README.md); solo la contradice donde lo dice expresamente, como
> excepción ([General §10](constitution/CONSTITUCION-GENERAL.md)).
>
> Hasta el 2027-01-01 estas reglas estaban en la constitución común (Mobile §2).
>
> **Última actualización: 2027-01-01**

---

## 1. Firma: clave de subida propia (excepción a Mobile §2)

Se dio de alta en Play con clave de subida propia antes de la regla de usar la de File Manager, y en
Play ya no se puede cambiar. No se repite en ninguna otra aplicación.

- El AAB para Play se firma con `Mobile/Shared/socratic-tdtonline-upload.keystore` (alias `tdtonline`): se
  compila normal y el AAB sin firmar se firma con `jarsigner` ([Mobile §12](constitution/CONSTITUCION-MOBILE.md)).
- Lo que se instala por USB va con la clave compartida, como el resto.
