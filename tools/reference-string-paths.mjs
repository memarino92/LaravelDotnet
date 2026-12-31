import fs from 'node:fs';

const module = await WebAssembly.instantiate(fs.readFileSync(process.argv[2]));
const api = module.instance.exports;
const input = api.input_ptr();
const suffix = api.suffix_ptr();
const memory = new Uint8Array(api.memory.buffer);
const rows = JSON.parse(fs.readFileSync(process.argv[3], 'utf8'));
for (const row of rows) {
    let bytes = Buffer.from(row.raw, 'base64');
    if (bytes.length >= 65536) throw new RangeError('Reference path exceeds its fixed buffer.');
    if (row.operation === 'classBasename') bytes = Buffer.from(bytes.map(value => value === 92 ? 47 : value));
    memory.set(bytes, input);
    let length = bytes.length;
    if (row.operation === 'dirname') {
        let levels = BigInt(row.levels);
        if (levels < 1n) { row.error = 'ValueError'; continue; }
        do {
            const previous = length;
            length = api.dirname_length(length);
            if (length >= previous) break;
        } while (--levels > 0n);
        row.result = Buffer.from(memory.subarray(input, input + length)).toString('base64');
    } else {
        const ending = Buffer.from(row.suffix ?? '', 'base64');
        if (ending.length >= 65536) throw new RangeError('Reference suffix exceeds its fixed buffer.');
        memory.set(ending, suffix);
        length = api.basename_length(length, ending.length);
        const output = api.output_ptr();
        row.result = Buffer.from(memory.subarray(output, output + length)).toString('base64');
    }
}
fs.writeFileSync(process.argv[4], JSON.stringify(rows));
