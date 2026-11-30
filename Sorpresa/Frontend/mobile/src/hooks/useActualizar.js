import { useEffect, useRef } from 'react';
import { alHaberCambios } from '../services/conexion';

export function useActualizar(cargar, ms = 5000) {
    const ultima = useRef(cargar);

    useEffect(() => {
        ultima.current = cargar;
    });

    useEffect(() => {
        const ejecutar = () => ultima.current();
        ejecutar();
        const reloj = setInterval(ejecutar, ms);
        const quitar = alHaberCambios(ejecutar);
        return () => {
            clearInterval(reloj);
            quitar();
        };
    }, [ms]);
}
