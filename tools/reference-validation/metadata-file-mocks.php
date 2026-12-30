<?php

namespace LaravelDotnetReference;

use Symfony\Component\HttpFoundation\File\File;
use Symfony\Component\HttpFoundation\File\UploadedFile;

// Only the methods configured by the pinned file-size tests are emulated.
trait MetadataFileBehavior
{
    public array $referenceReturns=[];
    public function method(string $name): MetadataReturn
    {
        if (!in_array($name,['getSize','isValid'],true)) throw new \RuntimeException('Unsupported metadata mock method '.$name);
        return new MetadataReturn($this,$name);
    }
    public function getSize(): int|false
    {
        if (!array_key_exists('getSize',$this->referenceReturns)) throw new \RuntimeException('File size was not configured by the pinned test.');
        return $this->referenceReturns['getSize'];
    }
}
class MetadataFile extends File { use MetadataFileBehavior; }
class MetadataUpload extends UploadedFile
{
    use MetadataFileBehavior;
    public function isValid(): bool { return $this->referenceReturns['isValid'] ?? false; }
}
final class MetadataReturn
{
    public function __construct(private object $file, private string $name) {}
    public function willReturn(mixed $value): void { $this->file->referenceReturns[$this->name]=$value; }
}
final class MetadataMockBuilder
{
    public function __construct(private string $class)
    {
        if (!in_array($class,[File::class,UploadedFile::class],true)) throw new \RuntimeException('Unsupported metadata mock class '.$class);
    }
    public function onlyMethods(array $methods): self
    {
        if (array_diff($methods,['getSize','isValid'])) throw new \RuntimeException('Unsupported metadata mock methods.');
        return $this;
    }
    public function setConstructorArgs(array $arguments): self { return $this; }
    public function getMock(): MetadataFile|MetadataUpload
    {
        return $this->class===File::class ? new MetadataFile(__FILE__,false) : new MetadataUpload(__FILE__,'reference.txt',null,UPLOAD_ERR_OK,true);
    }
}
