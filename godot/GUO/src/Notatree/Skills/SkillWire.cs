// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GUO.IO;

namespace GUO.Notatree.Skills
{
    internal enum SkillLayer : byte { Trunk, Specialty }

    internal enum SkillAttr : byte { For, Des, Int, Von }

    internal enum SkillDifficulty : byte { Easy, Average, Hard, VeryHard }

    internal enum SkillKind : byte { Passive, Active, Craft, Ritual, Social }

    /// <summary>Whether use teaches a skill anything: only when it is <see cref="Up"/>.</summary>
    internal enum SkillLock : byte { Up, Down, Locked }

    /// <summary>Another skill this one is worth a part of, in hundredths of a percent.</summary>
    internal readonly record struct SkillSource(ushort Skill, ushort Factor);

    internal sealed record SkillDomain(string Slug, string Name);

    /// <summary>A skill of the shard's catalog, the same for every character.</summary>
    internal sealed record SkillDef(ushort Id, byte Domain, SkillLayer Layer, ushort? Parent, SkillAttr Attr,
        SkillDifficulty Difficulty, SkillKind Kind, SkillSource[] Sources, string Slug, string Name, string Role);

    /// <summary>What the character has of a skill, in tenths of a point.</summary>
    internal readonly record struct SkillState(ushort Id, ushort Base, ushort Effective, ushort Peak, ushort Cap, SkillLock Lock)
    {
        /// <summary>Whether the character has anything to do with it: some practice, or a word on it.</summary>
        public bool IsMine => Base > 0 || Peak > 0 || Lock != SkillLock.Up;
    }

    /// <summary>What the shard says of skills.</summary>
    internal abstract record SkillNews
    {
        /// <summary>The catalog the client has is still the shard's.</summary>
        public sealed record UpToDate(uint Hash) : SkillNews;

        /// <summary>A piece of the catalog.</summary>
        public sealed record Piece(uint Hash, ushort DecayFloor, ushort Index, ushort Count, List<SkillDomain> Domains, List<SkillDef> Skills) : SkillNews;

        /// <summary>All the skills the character has something of.</summary>
        public sealed record All(List<SkillState> States) : SkillNews;

        /// <summary>The ones that changed.</summary>
        public sealed record Changed(List<SkillState> States) : SkillNews;

        /// <summary>The ones that can be used by asking for them.</summary>
        public sealed record Usable(List<ushort> Skills) : SkillNews;
    }

    /// <summary>
    /// The bytes of the shard's skills, <c>0xBF</c> <c>0x4E57</c>, both ways: notatree-uo RFC-0046, whose
    /// <c>uo-protocol/src/skills_ext.rs</c> is the other end. Pure: no engine, so
    /// <c>tools/notatree_tests</c> checks it.
    /// </summary>
    internal static class SkillWire
    {
        /// <summary>The <c>0xBF</c> subcommand ("NW").</summary>
        public const ushort Subcommand = 0x4E57;

        public const int MaxText = 256;

        private const int MaxDomains = 64, MaxSkills = 512, MaxSources = 16, MaxStates = 1024;
        private const ushort NoParent = 0xFFFF, Whole = 10_000;

        /// <summary>Asks for the catalog, unless it is still the one with this hash; 0 when there is none.</summary>
        public static byte[] AskCatalog(uint known)
        {
            byte[] packet = Packet(1, 10);
            BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(6), known);
            return packet;
        }

        /// <summary>Asks for all the character has.</summary>
        public static byte[] AskStates() => Packet(2, 6);

        /// <summary>Says whether use is to teach a skill anything.</summary>
        public static byte[] SetLock(ushort skill, SkillLock to)
        {
            byte[] packet = Packet(3, 9);
            BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(6), skill);
            packet[8] = (byte) to;
            return packet;
        }

        /// <summary>Uses a skill.</summary>
        public static byte[] Use(ushort skill)
        {
            byte[] packet = Packet(4, 8);
            BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(6), skill);
            return packet;
        }

        private static byte[] Packet(byte op, ushort length)
        {
            byte[] packet = new byte[length];
            packet[0] = 0xBF;
            BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(1), length);
            BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(3), Subcommand);
            packet[5] = op;
            return packet;
        }

        /// <summary>Reads what the shard says; <paramref name="p"/> sits after the subcommand. Null when it is malformed.</summary>
        public static SkillNews Read(ref StackDataReader p)
        {
            var bytes = new WireBytes(p.Buffer.Slice(p.Position, p.Remaining), MaxText);
            try
            {
                SkillNews news = bytes.U8() switch
                {
                    0 => new SkillNews.UpToDate(Hash(ref bytes)),
                    1 => ReadPiece(ref bytes),
                    2 => new SkillNews.All(ReadStates(ref bytes)),
                    3 => new SkillNews.Changed(ReadStates(ref bytes)),
                    4 => new SkillNews.Usable(ReadIds(ref bytes)),
                    _ => throw new InvalidDataException("no such news"),
                };
                return bytes.Left == 0 ? news : null;
            }
            catch (Exception ex) when (ex is InvalidDataException or DecoderFallbackException)
            {
                return null;
            }
        }

        private static uint Hash(ref WireBytes bytes) => bytes.U32() is > 0 and var hash ? hash : throw new InvalidDataException("no hash");

        private static int Count(int count, int most) => count <= most ? count : throw new InvalidDataException("too many");

        private static T Known<T>(byte raw) where T : struct, Enum
        {
            T value = System.Runtime.CompilerServices.Unsafe.As<byte, T>(ref raw);
            return Enum.IsDefined(value) ? value : throw new InvalidDataException("no such " + typeof(T).Name);
        }

        private static SkillNews.Piece ReadPiece(ref WireBytes bytes)
        {
            uint hash = Hash(ref bytes);
            ushort floor = bytes.U16(), index = bytes.U16(), count = bytes.U16();
            if (index >= count)
                throw new InvalidDataException("a piece past the last");
            var domains = new List<SkillDomain>();
            for (int left = Count(bytes.U8(), MaxDomains); left > 0; left--)
            {
                domains.Add(new SkillDomain(bytes.Text(), bytes.Text()));
                bytes.Text(); // The engine behind it is the shard's own affair.
            }
            var skills = new List<SkillDef>();
            for (int left = Count(bytes.U16(), MaxSkills); left > 0; left--)
                skills.Add(ReadSkill(ref bytes));
            return new SkillNews.Piece(hash, floor, index, count, domains, skills);
        }

        private static SkillDef ReadSkill(ref WireBytes bytes)
        {
            ushort id = bytes.U16();
            byte domain = bytes.U8();
            var layer = Known<SkillLayer>(bytes.U8());
            ushort parent = bytes.U16();
            if (layer == SkillLayer.Trunk != (parent == NoParent))
                throw new InvalidDataException("a trunk with a parent, or a specialty with none");
            var attr = Known<SkillAttr>(bytes.U8());
            var difficulty = Known<SkillDifficulty>(bytes.U8());
            var kind = Known<SkillKind>(bytes.U8());
            var sources = new SkillSource[Count(bytes.U8(), MaxSources)];
            for (int i = 0; i < sources.Length; i++)
            {
                sources[i] = new SkillSource(bytes.U16(), bytes.U16());
                if (sources[i].Factor is 0 or > Whole)
                    throw new InvalidDataException("no part of a skill");
            }
            return new SkillDef(id, domain, layer, parent == NoParent ? null : parent, attr, difficulty, kind, sources,
                bytes.Text(), bytes.Text(), bytes.Text());
        }

        private static List<SkillState> ReadStates(ref WireBytes bytes)
        {
            var states = new List<SkillState>();
            for (int left = Count(bytes.U16(), MaxStates); left > 0; left--)
                states.Add(new SkillState(bytes.U16(), bytes.U16(), bytes.U16(), bytes.U16(), bytes.U16(), Known<SkillLock>(bytes.U8())));
            return states;
        }

        private static List<ushort> ReadIds(ref WireBytes bytes)
        {
            var ids = new List<ushort>();
            for (int left = Count(bytes.U16(), MaxStates); left > 0; left--)
                ids.Add(bytes.U16());
            return ids;
        }
    }
}
