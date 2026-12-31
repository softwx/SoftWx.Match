// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Linq;

namespace SoftWx.Match.PersonBuilder {
    /// <summary>Builds entirely Hispanic names, with two family names, from small curated lists.</summary>
    internal static class HispanicNames {
        // Shares of the given name styles. The rest are a single name ("José").
        private const double MixedGenderChance = 0.03;    // "José María", "María Santiago"
        private const double LongMariaChance = 0.15;      // "María de los Ángeles", for women only
        private const double SecondNameChance = 0.15;     // "José Luis"

        private const double WomanChance = 0.5;
        private const double HyphenChance = 0.2;          // "García-López" instead of "García López"
        private const double NoAccentsChance = 0.5;       // "Jose Garcia Lopez"

        private const string Accented = "áéíóúñÁÉÍÓÚÑ";
        private const string Unaccented = "aeiounAEIOUN";

        private static readonly string[] MensNames = [
            "José", "Juan", "Luis", "Carlos", "Jesús", "Miguel", "Francisco", "Pedro", "Antonio", "Jorge", "Alejandro",
            "Javier", "Fernando", "Ricardo", "Raúl", "Eduardo", "Manuel", "Rafael", "Ángel", "Ramón", "Roberto", "Sergio",
            "Santiago", "Diego", "Andrés", "Héctor", "Óscar", "Rubén", "César", "Enrique", "Arturo", "Alberto", "Pablo",
            "Julio", "Gerardo", "Guillermo", "Joaquín", "Ignacio", "Esteban", "Rodrigo", "Tomás", "Vicente", "Salvador"
        ];

        private static readonly string[] WomensNames = [
            "María", "Guadalupe", "Rosa", "Ana", "Carmen", "Juana", "Margarita", "Leticia", "Verónica", "Patricia",
            "Gabriela", "Alejandra", "Yolanda", "Silvia", "Claudia", "Adriana", "Lucía", "Sofía", "Isabel", "Teresa",
            "Esperanza", "Xiomara", "Marisol", "Beatriz", "Mónica", "Elena", "Luz", "Rocío", "Catalina", "Josefina",
            "Dolores", "Pilar", "Consuelo", "Araceli", "Graciela", "Inés", "Ximena", "Valentina", "Camila", "Daniela"
        ];

        private static readonly string[] LongMariaEndings = [
            "de los Ángeles", "del Carmen", "del Rosario", "del Pilar", "de la Luz", "de Jesús", "de Lourdes",
            "de los Dolores", "del Socorro", "de la Concepción"
        ];

        private static readonly string[] FamilyNames = [
            "García", "Rodríguez", "Martínez", "Hernández", "López", "González", "Pérez", "Sánchez", "Ramírez", "Torres",
            "Flores", "Rivera", "Gómez", "Díaz", "Reyes", "Cruz", "Morales", "Ortiz", "Gutiérrez", "Chávez", "Ramos",
            "Ruiz", "Mendoza", "Álvarez", "Jiménez", "Castillo", "Vásquez", "Romero", "Moreno", "Herrera", "Medina",
            "Aguilar", "Vargas", "Guzmán", "Castro", "Fernández", "Muñoz", "Méndez", "Salazar", "Soto", "Delgado", "Peña",
            "Ríos", "Vega", "Sandoval", "Ortega", "Núñez", "Contreras", "Domínguez", "Guerrero", "Estrada", "Maldonado",
            "Santiago", "Acosta", "Figueroa", "Luna", "Molina", "Navarro", "Cabrera", "Campos", "Rojas", "Fuentes", "Ibarra",
            "Mejía", "Zúñiga", "Escobar", "Villanueva", "Cárdenas", "Trujillo", "Pacheco", "Quintero", "Montoya", "Orozco",
            "de la Cruz", "de León", "de la Rosa", "del Valle", "de la Torre"
        ];

        /// <summary>Creates a name such as "José" | "García López" or "María del Carmen" | "Rivera-de la Cruz".</summary>
        public static (string Given, string Family) Create(Random random) {
            string given = CreateGivenName(random);
            string family = Pick(FamilyNames, random) + (random.NextDouble() < HyphenChance ? "-" : " ") + Pick(FamilyNames, random);
            return random.NextDouble() < NoAccentsChance ? (RemoveAccents(given), RemoveAccents(family)) : (given, family);
        }

        private static string CreateGivenName(Random random) {
            bool isWoman = random.NextDouble() < WomanChance;
            string[] names = isWoman ? WomensNames : MensNames;
            string first = Pick(names, random);
            switch (random.NextDouble()) {
                case < MixedGenderChance:
                    return isWoman ? $"María {Pick(MensNames, random)}" : $"{first} María";
                case < MixedGenderChance + LongMariaChance:
                    return isWoman ? $"María {Pick(LongMariaEndings, random)}" : first;
                case < MixedGenderChance + LongMariaChance + SecondNameChance:
                    string second = Pick(names, random);
                    return second == first ? first : $"{first} {second}";
                default:
                    return first;
            }
        }

        private static string RemoveAccents(string name) => string.Concat(name.Select(letter => {
            int accented = Accented.IndexOf(letter);
            return accented < 0 ? letter : Unaccented[accented];
        }));

        private static string Pick(string[] items, Random random) => items[random.Next(items.Length)];
    }
}
