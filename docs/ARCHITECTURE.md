# P00 source structure

- **Domain** owns the status shape. **Application** defines the read port. **Infrastructure** queries SQL Server. **API** composes the modules and exposes live/ready and a synthetic summary. **Web** consumes the real API and has a deliberate unavailable state.
- SQL is separately initialized, and P00 has no runtime schema mutation. P01 introduces the EF migration chain with explicit clean and prior-baseline verification.
- Subsequent phases add authorization at the application service and SQL/query boundaries. PDF, model, transcription and simulator are external adapter ports, introduced in their respective phases.
- The two repository documentation registers support change decisions and customer discovery. Keep public evidence synthetic.
