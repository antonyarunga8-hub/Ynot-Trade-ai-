import { notFound } from "next/navigation";
import Markdown from "react-markdown";
import remarkGfm from "remark-gfm";
import { guide, guides } from "@/lib/guides";

export const generateStaticParams = async () => (await guides()).map(({ slug }) => ({ slug }));
/** Guides are plain files that also read well on GitHub, so their relative links are mapped to routes here. */
const url = (u: string) => u.replace(/^\.\.\/\.\.\/assets\/screenshots\//, "/guide-images/").replace(/^([a-z-]+)\.md$/, "/help/$1");

export async function generateMetadata({ params }: { params: Promise<{ slug: string }> }) {
  const text = await guide((await params).slug);
  return { title: text?.match(/^# (.+)$/m)?.[1] };
}

export default async function Guide({ params }: { params: Promise<{ slug: string }> }) {
  const text = await guide((await params).slug);
  if (!text) notFound();
  return <article className="guide panel"><Markdown remarkPlugins={[remarkGfm]} urlTransform={url}>{text}</Markdown></article>;
}
